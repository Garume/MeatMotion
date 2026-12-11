using System;
using System.Runtime.CompilerServices;
using Unity.Collections.LowLevel.Unsafe;

namespace MeatMotion
{
    // Advances a page of float bindings in one pass: a kernel samples every root, then one loop
    // calls the setters in root order. Anything a page cannot express goes back to the world,
    // which advances one binding at a time.
    [Unity.IL2CPP.CompilerServices.Il2CppSetOption(Unity.IL2CPP.CompilerServices.Option.NullChecks, false)]
    [Unity.IL2CPP.CompilerServices.Il2CppSetOption(Unity.IL2CPP.CompilerServices.Option.ArrayBoundsChecks, false)]
    internal static class FloatPages
    {
        // Every float binding stores its target as an object and its setter as Action<float, T>.
        // A page may mix target types, setters, endpoints, easing, start times, delays and loops.
        [MethodImpl(Jit.Optimized)]
        internal static unsafe void Advance(MotionWorld world, ref int index, int count, double dt)
        {
            int boundary = Math.Min(count, index - index % MotionPage.Size + MotionPage.Size);
            if (!MotionPage.Runs(index, boundary, count) || !(dt >= 0) || !Find(world, index, boundary))
            {
                MotionWorld.AdvanceIndividually(world, ref index, boundary, dt);
                return;
            }
            int origin = index - index % MotionPage.Size;
            ref var block = ref world.Pages[index / MotionPage.Size];
            var channels = (FloatChannels)block.Channels;
            // Roots after the page's end have not joined it yet; Tick advances them on their own.
            boundary = Math.Min(boundary, block.End);
            // Stop before the next root that Tick advances on its own; the page resumes after it.
            if (block.HasExceptions) boundary = origin + channels.NextException(index - origin, boundary - origin);
            bool sharedSetter = block.SharedSetter, sparse = block.Sparse, timeline = block.Timeline;
            var order = world.Roots;
            var stamps = world.Times;
            ref var first = ref world.Data[order[index]];
            // Times holds time bases: a binding's time is its base plus this clock (MotionWorld.Elapsed).
            double clock = world.Clocks[(int)first.TimeKind];
            var setter = UnsafeUtility.As<Delegate, Action<float, object>>(ref first.Setter);
            var targets = channels.Targets;
            double time = 0;
            float t = float.NaN;
            // Set when a page whose bindings started together, each with its own duration and easing,
            // has one that ends in this step: every binding is then sampled from its own time and the
            // ones that end are ended in place, without leaving the page run.
            bool ending = false;
            if (!timeline && block.SharedClock)
            {
                time = stamps[order[index]] + clock;
                if (!(time < block.EarliestEnd) && !first.Timed && first.Curve == null && !block.SharedProgress &&
                    channels.Curves != null)
                    ending = true;
                else if (!(time < block.EarliestEnd))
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
                    int head = order[index];
                    ref var timing = ref world.Timings[head];
                    int completed = world.CompletedLoops(head);
                    t = timing.Sample(time, false, ref first, out int loops, out bool delayed, out bool ended);
                    // Ending fires user code in order. A new loop count is published per binding.
                    if (ended || (loops != completed && !block.LoopKernel))
                    {
                        MotionWorld.AdvanceIndividually(world, ref index, boundary, dt);
                        return;
                    }
                    if (loops != completed) timeline = true;
                    else if (delayed && timing.SkipDelay)
                    {
                        index = boundary;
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
            // Tweens created together share a clock. When each has its own duration or easing, the
            // workers sampled the page from each binding's time like a staggered page (the same values):
            // their samples serve it, which the first update after creating many would otherwise
            // compute on the main thread. A shared progress (a shared timeline) is not sampled there.
            bool taken = false;
            if (!timeline && block.SharedClock && sharedSetter && !sparse && !ending &&
                !(float.IsNaN(t) && (taken = PagePrecompute.TryTake(world, ref block, PagePrecompute.Staggered, dt))))
            {
                fixed (FloatCurve* curves = channels.Curves)
                fixed (float* output = values)
                    FloatCurveKernel.Evaluate(curves + (begin - origin), output, boundary - begin, time, t);
                WriteValues(world, ref index, boundary, origin, setter, targets, values, time);
                return;
            }
            var setters = channels.Setters;
            var speeds = block.Scaled ? channels.Speeds : null;
            // Each binding's sample sits at i - sampleBase in values, loop samples and stops: the page's
            // own samples start at begin, the workers' samples are indexed by root index.
            int sampleBase = begin;
            var stops = world.StopSamples;
            // The bindings that end in this step, if any: ends[endsAt + k] + endsBase are their root indices.
            var ends = world.EndSamples;
            int endsAt = 0, endsBase = begin, endCount = 0;
            fixed (float* output = values)
            fixed (int* slots = order)
            fixed (double* started = stamps)
            fixed (byte* stop = stops)
            fixed (double* cursor = world.ClockSamples)
            fixed (float* rate = speeds)
            {
                if (timeline)
                {
                    var state = world.LoopSamples;
                    if (PagePrecompute.TryTake(world, ref block, PagePrecompute.Timeline, dt))
                    {
                        var buffers = world.Precomputed;
                        values = buffers.Values;
                        state = buffers.Loops;
                        stops = buffers.Stop;
                        sampleBase = 0;
                    }
                    else
                        fixed (TimelineCurve* curves = channels.Timelines)
                        fixed (int* loops = state)
                            FloatCurveKernel.EvaluateTimelinesAll(curves + (begin - origin), slots + begin, started,
                                rate == null ? null : rate + (begin - origin), output, loops, stop,
                                boundary - begin, clock);
                    if (sharedSetter)
                        WriteTimeline(world, ref index, boundary, origin, sampleBase, clock, speeds, setter, targets, values, stops, state, channels.Loops);
                    else
                        WriteTimelineEach(world, ref index, boundary, origin, sampleBase, clock, speeds, setters, targets, values, stops, state, channels.Loops);
                    return;
                }
                fixed (FloatCurve* curves = channels.Curves)
                {
                    // A shared progress comes from a timeline or an AnimationCurve: every binding up to
                    // boundary is in progress. Other pages sample each binding at its own time.
                    if (!float.IsNaN(t))
                    {
                        FloatCurveKernel.EvaluateShared(curves + (begin - origin), cursor, output, boundary - begin, time, t);
                        stops = MotionWorld.NoStops;
                    }
                    else if (taken || PagePrecompute.TryTake(world, ref block, PagePrecompute.Staggered, dt))
                    {
                        values = world.Precomputed.Values;
                        stops = world.Precomputed.Stop;
                        sampleBase = 0;
                        ends = world.Precomputed.Ends;
                        endsAt = endsBase = origin;
                        endCount = PagePrecompute.EndsOf(world, ref block);
                    }
                    else
                        fixed (int* list = ends)
                            endCount = FloatCurveKernel.EvaluateStaggeredAll(curves + (begin - origin), slots + begin, started,
                                rate == null ? null : rate + (begin - origin), output, stop,
                                list, boundary - begin, clock);
                }
            }
            if (endCount > 0) TouchEnding(world, index, ends, endsAt, endsBase, endCount);
            if (sharedSetter) WriteTimed(world, ref index, boundary, origin, sampleBase, clock, speeds, setter, targets, values, stops, channels.Curves);
            else WriteTimedEach(world, ref index, boundary, origin, sampleBase, clock, speeds, setters, targets, values, stops, channels.Curves);
        }

        // Reads the slot state of every binding that ends in this page before the page writes any value.
        // It is rarely in the cache; read one after another in this short loop, the processor fetches
        // the states at the same time instead of waiting for each one in the write loop (EndPlain).
        static int touched;
        static void TouchEnding(MotionWorld world, int index, int[] ends, int at, int rootBase, int count)
        {
            var order = world.Roots;
            var states = world.States;
            int sum = 0;
            for (int k = 0; k < count; k++)
            {
                int i = rootBase + ends[at + k];
                if (i < index) continue;
                int slot = order[i];
                if (slot >= 0) sum += states[slot].Loops;
            }
            touched += sum;
        }

        // The write loops are separate methods: each is compiled on its own, and a failing setter
        // leaves index at its binding. Every loop stops as soon as user code changes the world.
        static void WriteValue(MotionWorld world, ref int index, int end, int origin, Action<float, object> setter,
            object[] targets, float value, double time)
        {
            long version = world.Revision;
            int i = index;
            try
            {
                do
                {
                    world.AdvancedTo = i + 1;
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
            long version = world.Revision;
            int i = index;
            try
            {
                do
                {
                    world.AdvancedTo = i + 1;
                    int slot = order[i];
                    if (slot >= 0)
                        setter(value, targets[i - origin]);
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        // values starts at the binding index names.
        static void WriteValues(MotionWorld world, ref int index, int end, int origin, Action<float, object> setter,
            object[] targets, float[] values, double time)
        {
            long version = world.Revision;
            int begin = index, i = index;
            try
            {
                do
                {
                    world.AdvancedTo = i + 1;
                    setter(values[i - begin], targets[i - origin]);
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        // The loops below take a sample per binding: values[i - begin], with stops[i - begin] set for a
        // binding that leaves its range in this step. A binding's time is its start plus the clock, as
        // its sample's was; the start is not written. A binding that leaves its range is ended in
        // place, the way Tick ends one (Seek). The loop goes on as long as that only removed the binding from its page.
        internal static bool End(MotionWorld world, int slot, double time, ref long version)
        {
            PageStats.CountSeek();
            world.NodeAt(slot).Seek(time, ticking: true);
            return Settled(world, slot, ref version);
        }

        // Ends a binding of a page without timing that reaches its end with nothing hooked to it, or
        // only callbacks and observers: it writes the value Seek writes and releases the motion as
        // Release does, but reads nothing from the node, which in a large world is rarely in the
        // cache, unless it has callbacks to call. Tweens that end on their own all the time (UI,
        // effects) spend most of their ending there. If the write throws or runs user code that
        // changes the world, the node finishes the way Seek would.
        static bool EndPlain(MotionWorld world, int slot, int index, double time, in FloatCurve curve,
            Action<float, object> setter, object target, ref long version)
        {
            PageStats.CountSeek();
            // A seek or a speed change from the setter moves the time base.
            double start = world.Times[slot];
            int generation = world.States[slot].Version;
            world.BeginPlainEnd(slot);
            float progress = EaseUtility.Evaluate(1f, curve.Ease);
            bool failed = false;
            try { setter(progress == 1f ? curve.To : UnityEngine.Mathf.LerpUnclamped(curve.From, curve.To, progress), target); }
            catch (Exception ex)
            {
                MotionDispatcher.Report(ex);
                failed = true;
            }
            // The setter may also have hooked the motion (an await or a sequence that observes its end):
            // then Release, which notifies them, ends it.
            if (failed || world.Revision != version || world.Times[slot] != start || !world.EndsPlain(slot))
            {
                world.NodeAt(slot).FinishPlainEnd(failed, generation);
                return Settled(world, slot, ref version);
            }
            world.EndPlain(slot, index, time);
            version = world.Revision;
            if (!world.EndsWithCallbacks(slot)) return true;
            // The callbacks may change the world: the caller goes on only if they did not.
            world.NotifyPlainEnd(slot);
            return world.Revision == version;
        }

        // Whether the loop may go on after ending the binding in slot: the end only removed it.
        internal static bool Settled(MotionWorld world, int slot, ref long version)
        {
            long now = world.Revision;
            if (now == version) return true;
            if (now != version + 1 || world.RootOf(slot) >= 0) return false;
            version = now;
            return true;
        }

        static void WriteTimed(MotionWorld world, ref int index, int end, int origin, int begin, double clock, float[] speeds, Action<float, object> setter,
            object[] targets, float[] values, byte[] stops, FloatCurve[] curves)
        {
            var order = world.Roots;
            var stamps = world.Times;
            long version = world.Revision;
            int i = index;
            try
            {
                do
                {
                    world.AdvancedTo = i + 1;
                    int slot = order[i];
                    if (slot >= 0)
                    {
                        if (stops[i - begin] != 0)
                        {
                            double time = stamps[slot] + (speeds == null ? clock : clock * speeds[i - origin]);
                            bool on = time >= curves[i - origin].Duration && world.EndsPlain(slot)
                                ? EndPlain(world, slot, i, time, in curves[i - origin], setter, targets[i - origin], ref version)
                                : End(world, slot, time, ref version);
                            if (!on)
                            {
                                i++;
                                break;
                            }
                        }
                        else
                        {
                            setter(values[i - begin], targets[i - origin]);
                        }
                    }
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        // samples holds each binding's completed loops, with the sign bit set while a skipped
        // delay withholds its value. A new loop count is published before the setter runs.
        static void WriteTimeline(MotionWorld world, ref int index, int end, int origin, int begin, double clock, float[] speeds, Action<float, object> setter,
            object[] targets, float[] values, byte[] stops, int[] samples, int[] published)
        {
            var order = world.Roots;
            var stamps = world.Times;
            long version = world.Revision;
            int i = index;
            try
            {
                do
                {
                    world.AdvancedTo = i + 1;
                    int slot = order[i];
                    if (slot >= 0)
                    {
                        if (stops[i - begin] != 0)
                        {
                            double time = stamps[slot] + (speeds == null ? clock : clock * speeds[i - origin]);
                            if (!End(world, slot, time, ref version))
                            {
                                i++;
                                break;
                            }
                        }
                        else
                        {
                            int sample = samples[i - begin];
                            int completed = sample & int.MaxValue;
                            int previous = published[i - origin];
                            bool looped = false;
                            if (completed != previous)
                            {
                                published[i - origin] = completed;
                                // The slot's count, not the page's: Tick may have advanced the binding
                                // on its own since the page last published (and called the callback then).
                                ref int loops = ref world.States[slot].Loops;
                                int before = loops;
                                loops = completed;
                                if (completed > before && (world.States[slot].Flags & SlotFlags.LoopCallback) != 0) looped = true;
                            }
                            if (!looped)
                            {
                                if (sample >= 0) setter(values[i - begin], targets[i - origin]);
                            }
                            else
                            {
                                int generation = world.States[slot].Version;
                                if (sample >= 0)
                                {
                                    try { setter(values[i - begin], targets[i - origin]); }
                                    catch (Exception ex) { LoopWriteFailed(world, slot, generation, ex); }
                                }
                                LoopCompleted(world, slot, generation, version, completed);
                            }
                        }
                    }
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        // A loop callback after the binding's value, as MotionNode.Seek calls it: once per step with the
        // loop count the node has after the write (the setter may seek its own motion), unless the write
        // released or reused the motion.
        // version is the world's revision before the write: unless the write ran user code that changed
        // the world (a seek, a cancel), the count is the one the page published, completed.
        // The callback is read from the world (MotionWorld.LoopCallbacks): the node is reached only when
        // user code changed the world and the count must be read again.
        internal static void LoopCompleted(MotionWorld world, int slot, int generation, long version, int completed)
        {
            var flags = world.States[slot].Flags;
            if ((flags & SlotFlags.Active) == 0 || world.States[slot].Version != generation) return;
            int loops = world.Revision == version ? completed : world.NodeAt(slot).CompletedLoops;
            try { world.LoopCallbackOf(slot)?.Invoke(loops); }
            catch (Exception ex) { MotionDispatcher.Report(ex); }
        }

        // A write at a loop boundary that threw, handled as MotionNode.ApplySample does, so that the loop
        // callback still runs unless the error cancelled the motion.
        internal static void LoopWriteFailed(MotionWorld world, int slot, int generation, Exception ex)
        {
            MotionDispatcher.Report(ex);
            var node = world.NodeAt(slot);
            if (node.Active && node.Version == generation && node.Data.CancelOnError) node.Release(false);
        }

        static void WriteTimelineEach(MotionWorld world, ref int index, int end, int origin, int begin, double clock, float[] speeds, Delegate[] setters,
            object[] targets, float[] values, byte[] stops, int[] samples, int[] published)
        {
            var order = world.Roots;
            var stamps = world.Times;
            long version = world.Revision;
            int i = index;
            try
            {
                do
                {
                    world.AdvancedTo = i + 1;
                    int slot = order[i];
                    if (slot >= 0)
                    {
                        if (stops[i - begin] != 0)
                        {
                            double time = stamps[slot] + (speeds == null ? clock : clock * speeds[i - origin]);
                            if (!End(world, slot, time, ref version))
                            {
                                i++;
                                break;
                            }
                        }
                        else
                        {
                            int sample = samples[i - begin];
                            int completed = sample & int.MaxValue;
                            int previous = published[i - origin];
                            bool looped = false;
                            if (completed != previous)
                            {
                                published[i - origin] = completed;
                                // The slot's count, not the page's: Tick may have advanced the binding
                                // on its own since the page last published (and called the callback then).
                                ref int loops = ref world.States[slot].Loops;
                                int before = loops;
                                loops = completed;
                                if (completed > before && (world.States[slot].Flags & SlotFlags.LoopCallback) != 0) looped = true;
                            }
                            int generation = looped ? world.States[slot].Version : 0;
                            if (sample >= 0)
                            {
                                var call = setters[i - origin];
                                if (!looped) UnsafeUtility.As<Delegate, Action<float, object>>(ref call)(values[i - begin], targets[i - origin]);
                                else
                                {
                                    try { UnsafeUtility.As<Delegate, Action<float, object>>(ref call)(values[i - begin], targets[i - origin]); }
                                    catch (Exception ex) { LoopWriteFailed(world, slot, generation, ex); }
                                }
                            }
                            if (looped) LoopCompleted(world, slot, generation, version, completed);
                        }
                    }
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        static void WriteTimedEach(MotionWorld world, ref int index, int end, int origin, int begin, double clock, float[] speeds, Delegate[] setters,
            object[] targets, float[] values, byte[] stops, FloatCurve[] curves)
        {
            var order = world.Roots;
            var stamps = world.Times;
            long version = world.Revision;
            int i = index;
            try
            {
                do
                {
                    world.AdvancedTo = i + 1;
                    int slot = order[i];
                    if (slot >= 0)
                    {
                        if (stops[i - begin] != 0)
                        {
                            double time = stamps[slot] + (speeds == null ? clock : clock * speeds[i - origin]);
                            bool on;
                            if (time >= curves[i - origin].Duration && world.EndsPlain(slot))
                            {
                                var call = setters[i - origin];
                                on = EndPlain(world, slot, i, time, in curves[i - origin],
                                    UnsafeUtility.As<Delegate, Action<float, object>>(ref call), targets[i - origin], ref version);
                            }
                            else on = End(world, slot, time, ref version);
                            if (!on)
                            {
                                i++;
                                break;
                            }
                        }
                        else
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

        // Takes a binding's new speed (speed) or a seek into its page in place, when the page samples
        // each binding at its own time: the page drops only the samples taken ahead of the change.
        // Returns false when the page must be built again: one that shares a clock, one without
        // per-binding speeds, or one that leaves this binding to Tick.
        internal static bool Retime(MotionWorld world, int index, bool speed)
        {
            int page = index / MotionPage.Size;
            if (index < 0 || page >= world.Pages.Length) return false;
            ref var block = ref world.Pages[page];
            if (!block.Checked || !block.Compatible || !block.Float || block.SharedClock || index < block.Head || index >= block.End)
                return false;
            var channels = (FloatChannels)block.Channels;
            if (block.HasExceptions && channels.IsException(index % MotionPage.Size)) return false;
            int slot = world.Roots[index];
            if (slot < 0) return false;
            if (speed)
            {
                ref var item = ref world.Data[slot];
                if (!block.Scaled || (item.SpecialPlayback && !item.Scaled)) return false;
                // A worker may be reading this page's speeds.
                PagePrecompute.Leave(world, ref block);
                channels.Speeds[index % MotionPage.Size] = world.NodeAt(slot).Speed;
            }
            block.Epoch++;
            world.Revision++;
            return true;
        }

        // After a seek that Retime kept in its page: the loops the seek published to the node.
        internal static void Published(MotionWorld world, int index, MotionNode node)
        {
            ref var block = ref world.Pages[index / MotionPage.Size];
            if (!block.Checked || !block.Timeline || world.Roots[index] != node.Slot) return;
            var loops = ((FloatChannels)block.Channels).Loops;
            if (loops != null) loops[index % MotionPage.Size] = node.CompletedLoops;
        }

        // Builds or extends the page that Advance would find for floats created since the last tick, at
        // the start of the tick (MotionWorld.PrepareCreated), as ValuePages.Prepare does for values.
        internal static void Prepare(MotionWorld world, int index, int end)
        {
            int page = index / MotionPage.Size;
            int from = page < world.Pages.Length && world.Pages[page].Checked ? world.Pages[page].Head : index;
            if (MotionPage.Runs(from, end, world.RootCount)) Find(world, from, end);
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
                // Roots appended since the page was built join it (Extend).
                if (cached.Checked && cached.End < end && cached.Compatible && cached.Float && Extend(world, ref cached, end))
                    return index >= cached.Head && index < cached.End &&
                           !(cached.HasExceptions && ((FloatChannels)cached.Channels).IsException(index % MotionPage.Size));
            }
            return (world.IsPageHead(index) || OnlyOthersBefore(world, index)) && Build(world, index, end);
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
            (item.SpecialPlayback && !item.Scaled) || item.TimeKind != first.TimeKind || item.Advance != MotionAdvance.Float;

        static bool Build(MotionWorld world, int begin, int end)
        {
            int page = begin / MotionPage.Size;
            if (page >= world.Pages.Length) Array.Resize(ref world.Pages, 1 + (world.RootCount - 1) / MotionPage.Size);
            ref var block = ref world.Pages[page];
            // A worker may be reading this page's channels.
            PagePrecompute.Leave(world, ref block);
            block.Reset();
            int origin = begin - begin % MotionPage.Size;
            bool sparse = begin != origin, sharedProgress = true, sharedEndpoints = true, sharedClock = true, sharedSetter = true;
            ref var first = ref world.Data[world.Roots[begin]];
            int firstSlot = world.Roots[begin];
            double start = world.Times[world.Roots[begin]];
            double earliest = first.Duration;
            bool anyTimed = first.Timed, allTimed = first.Timed, sameTimeline = true;
            // Tweens created since the last tick join the page and start with it (StartEarly), as in
            // ValuePages.Build; otherwise the first update after creating many advanced each one on its own.
            bool fresh = !first.Started;
            bool sameCurve = true, curved = first.Curve != null;
            bool scaled = first.Scaled;
            // Not stackalloc: a method with a localloc cannot be jitted at tier 0 with on-stack replacement,
            // so CoreCLR compiled this one fully optimized, about a millisecond in the first update.
            var exceptions = world.PageExceptions;
            Array.Clear(exceptions, 0, exceptions.Length);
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
                fresh |= !other.Started;
                if (other.Timed)
                {
                    anyTimed = true;
                    sameTimeline &= first.Timed && first.Ease == other.Ease && world.Timings[firstSlot].SameClock(in world.Timings[slot]) &&
                        world.CompletedLoops(firstSlot) == world.CompletedLoops(slot);
                }
                else allTimed = false;
                sameCurve &= ReferenceEquals(first.Curve, other.Curve) && (first.Curve == null || first.Duration == other.Duration);
                curved |= other.Curve != null;
                sharedClock &= world.Times[slot] == start;
                scaled |= other.Scaled;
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
            // Bindings at their own speeds drift apart: each samples its own time.
            if (scaled) sharedClock = false;
            // One sample serves a page whose bindings share a timeline, or an AnimationCurve and duration.
            // A shared timeline does not take holes: once one is cancelled, each binding samples its own.
            bool sharedTimeline = allTimed && sameTimeline && sharedClock && sameCurve && !sparse;
            bool timeline = anyTimed && !sharedTimeline;
            // AnimationCurves are evaluated by the scheduler, not by the kernels. Loop callbacks run from the
            // page write, after the value (WriteTimeline).
            if (timeline && curved) return false;
            if (!anyTimed && (!sameCurve || (curved && !sharedClock))) return false;
            sharedProgress &= sharedClock;
            bool loopKernel = anyTimed && !curved;
            var channels = block.Channels as FloatChannels ?? new FloatChannels(MotionPage.Size);
            var curves = timeline || (sharedSetter && sharedProgress && sharedEndpoints)
                ? null : (channels.Curves ??= new FloatCurve[MotionPage.Size]);
            var setters = sharedSetter ? null : (channels.Setters ??= new Delegate[MotionPage.Size]);
            var timelines = loopKernel ? (channels.Timelines ??= new TimelineCurve[MotionPage.Size]) : null;
            var loops = loopKernel ? (channels.Loops ??= new int[MotionPage.Size]) : null;
            var targets = channels.Targets;
            var speeds = scaled ? (channels.Speeds ??= new float[MotionPage.Size]) : null;
            Array.Copy(exceptions, channels.Exceptions, exceptions.Length);
            for (int i = begin; i < end; i++)
            {
                int slot = world.Roots[i];
                if (slot < 0 || (anyException && channels.IsException(i - origin))) continue;
                Store(world, slot, i - origin, targets, setters, curves, timelines, loops, speeds);
            }
            if (fresh) StartFresh(world, channels, begin, end, origin, anyException);
            block.Channels = channels;
            block.Scaled = scaled;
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

        // Starts the roots from begin to end that the page took before their first update (StartEarly).
        static void StartFresh(MotionWorld world, FloatChannels channels, int begin, int end, int origin, bool exceptions)
        {
            for (int i = begin; i < end; i++)
            {
                int slot = world.Roots[i];
                if (slot < 0 || (exceptions && channels.IsException(i - origin))) continue;
                ref var item = ref world.Data[slot];
                if (!item.Started) world.StartEarly(ref item, i);
            }
        }

        // Copies what a page run reads about the binding in slot into position at of the page.
        static void Store(MotionWorld world, int slot, int at, object[] targets, Delegate[] setters, FloatCurve[] curves,
            TimelineCurve[] timelines, int[] loops, float[] speeds)
        {
            ref var item = ref world.Data[slot];
            targets[at] = item.State;
            if (speeds != null) speeds[at] = item.Scaled ? world.NodeAt(slot).Speed : 1f;
            if (setters != null) setters[at] = item.Setter;
            if (curves != null)
                curves[at] = new FloatCurve { From = item.From, To = item.To, Duration = item.Duration, Ease = item.Ease };
            if (timelines != null)
            {
                var curve = new TimelineCurve { Duration = item.Duration, From = item.From, To = item.To, Ease = item.Ease };
                loops[at] = 0;
                if (item.Timed)
                {
                    ref var timing = ref world.Timings[slot];
                    curve.Timed = timing.Loops == 1 && timing.DelayType == DelayType.FirstLoop &&
                        timing.LoopType == LoopType.Restart ? (byte)2 : (byte)1;
                    curve.Length = timing.Length;
                    curve.Delay = timing.Delay;
                    curve.Loops = timing.Loops;
                    curve.DelayType = timing.DelayType;
                    curve.LoopType = timing.LoopType;
                    curve.SkipDelay = timing.SkipDelay ? (byte)1 : (byte)0;
                    loops[at] = world.CompletedLoops(slot);
                }
                timelines[at] = curve;
            }
        }

        // Adds the roots appended after a page was built, up to end, without building the page again;
        // the ones that have not started yet start with it (StartFresh). A page whose bindings each sample their own time
        // (a timeline page or a staggered page) takes any binding that Build would have accepted with
        // its others. Anything that would change how the page runs, such as a shared clock, a new
        // setter in a page that shares one, a curve or a loop callback, builds the page again instead.
        // UI code that keeps creating a few tweens every frame appends to the last page this way.
        static bool Extend(MotionWorld world, ref MotionPage block, int end)
        {
            var channels = (FloatChannels)block.Channels;
            bool timeline = block.Timeline;
            if (!block.AcceptsHoles || (timeline ? !block.LoopKernel || channels.Timelines == null :
                    block.SharedClock || channels.Curves == null))
            {
                block.Reset();
                return false;
            }
            // A worker may be reading this page's channels.
            PagePrecompute.Leave(world, ref block);
            int origin = block.Head - block.Head % MotionPage.Size;
            ref var first = ref world.Data[world.Roots[block.Head]];
            var setters = block.SharedSetter ? null : channels.Setters;
            var curves = timeline ? null : channels.Curves;
            var timelines = timeline ? channels.Timelines : null;
            var loops = timeline ? channels.Loops : null;
            int i = block.End;
            bool fresh = false;
            for (; i < end; i++)
            {
                int at = i - origin;
                ulong bit = 1UL << (at & 63);
                channels.Exceptions[at >> 6] &= ~bit;
                int slot = world.Roots[i];
                if (slot < 0)
                {
                    channels.ClearTarget(at);
                    block.Sparse = true;
                    continue;
                }
                ref var item = ref world.Data[slot];
                if (IsOther(ref item, ref first))
                {
                    channels.ClearTarget(at);
                    channels.Exceptions[at >> 6] |= bit;
                    block.HasExceptions = true;
                    continue;
                }
                fresh |= !item.Started;
                if (item.Curve != null || (setters == null && !ReferenceEquals(item.Setter, first.Setter)) || (item.Scaled && !block.Scaled) ||
                    (!timeline && item.Timed))
                {
                    block.Reset();
                    return false;
                }
                Store(world, slot, at, channels.Targets, setters, curves, timelines, loops, block.Scaled ? channels.Speeds : null);
            }
            if (fresh) StartFresh(world, channels, block.End, i, origin, true);
            block.End = i;
            block.Epoch++;
            return true;
        }
    }
}
