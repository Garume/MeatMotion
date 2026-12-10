using System;
using System.Runtime.CompilerServices;

namespace MeatMotion
{
    // Advances a page of typed value tracks: vectors, colors, strings and vibration. The track's
    // ValuePage samples the values; the loops here commit each time and call the sinks in root order.
    [Unity.IL2CPP.CompilerServices.Il2CppSetOption(Unity.IL2CPP.CompilerServices.Option.NullChecks, false)]
    [Unity.IL2CPP.CompilerServices.Il2CppSetOption(Unity.IL2CPP.CompilerServices.Option.ArrayBoundsChecks, false)]
    internal static class ValuePages
    {
        // Value tracks with a page record this typed entry point. Consecutive tracks of one
        // closed type advance together; sequences, other bindings and endpoints return to Tick.
        [MethodImpl(Jit.Optimized)]
        internal static void Advance<T>(MotionWorld world, ref int index, int count, double dt) where T : class
        {
            int boundary = Math.Min(count, index - index % MotionPage.Size + MotionPage.Size);
            if (MotionPage.Runs(index, boundary, count) && dt >= 0 && Find<T>(world, index, boundary))
            {
                int origin = index - index % MotionPage.Size;
                ref var block = ref world.Pages[index / MotionPage.Size];
                var channels = (ValueChannels<T>)block.Channels;
                var page = channels.ValuePage;
                var order = world.Roots;
                var stamps = world.Times;
                ref var first = ref world.Data[order[index]];
                // Times holds time bases: a track's time is its base plus this clock (MotionWorld.Elapsed).
                double clock = world.Clocks[(int)first.TimeKind];
                if (block.Timeline)
                {
                    // Roots after the page's end have not started yet; Tick advances them on their own.
                    if (page.AdvanceTimeline(world, ref block, ref index, Math.Min(boundary, block.End), origin, dt, clock)) return;
                }
                else if (!block.SharedClock)
                {
                    if (page.AdvanceFlexible(world, ref index, boundary, origin, 0, float.NaN, channels.Curves, clock)) return;
                }
                else
                {
                    double time = stamps[order[index]] + clock;
                    // Advance the tracks before the first one that ends; Tick ends that one in order.
                    if (!(time < block.EarliestEnd)) boundary = world.FirstEnding(ref block, index, boundary, time);
                    if (boundary > index)
                    {
                        float t = float.NaN;
                        bool usable = true, skip = false;
                        if (first.Timed)
                        {
                            int head = order[index];
                            ref var timing = ref world.Timings[head];
                            t = timing.Sample(time, false, ref first, out int loops, out bool delayed, out bool ended);
                            // Crossing a boundary publishes the loop count and fires user code in order.
                            usable = !ended && loops == world.CompletedLoops(head);
                            skip = delayed && timing.SkipDelay;
                        }
                        else if (block.SharedProgress)
                            t = first.EaseAt((float)(time / first.Duration));
                        var curves = block.SharedProgress ? null : channels.Curves;
                        if (usable && skip)
                        {
                            index = boundary;
                            return;
                        }
                        if (usable && (block.Sparse || index != origin))
                        {
                            if (page.AdvanceFlexible(world, ref index, boundary, origin, time, t, curves, clock)) return;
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

        // Builds or extends the page that Advance would find for tweens created since the last tick, at
        // the start of the tick: creating them has just left their data, node and track in the cache,
        // which the update loop evicts before it reaches them at the end of the roots. Advance then finds
        // the page ready. Only where Advance would look for a page (MotionPage.Runs from its head).
        internal static void Prepare<T>(MotionWorld world, int index, int end) where T : class
        {
            int page = index / MotionPage.Size;
            int from = page < world.Pages.Length && world.Pages[page].Checked ? world.Pages[page].Head : index;
            if (MotionPage.Runs(from, end, world.RootCount)) Find<T>(world, from, end);
        }

        static bool Find<T>(MotionWorld world, int index, int end) where T : class
        {
            int page = index / MotionPage.Size;
            if (page < world.Pages.Length)
            {
                ref var cached = ref world.Pages[page];
                // Only pages that accept holes can resume after their head.
                if (cached.Checked && cached.End == end)
                {
                    if (!(cached.Compatible && !cached.Float && (index == cached.Head || (cached.AcceptsHoles && index > cached.Head))))
                        return false;
                    if (cached.Fresh) StartFresh(world, ref cached);
                    return true;
                }
                // Tweens created since the last tick were appended after a timeline page: it takes them
                // as they are instead of being built again (each frame of a workload that keeps creating
                // tweens appends to the last page).
                if (cached.Checked && cached.Compatible && !cached.Float && cached.Timeline && cached.End < end &&
                    index >= cached.Head && Extend<T>(world, ref cached, end))
                {
                    if (cached.Fresh) StartFresh(world, ref cached);
                    return true;
                }
            }
            // A page of tweens created since the last tick is built as a timeline page (BuildTimeline).
            return world.IsPageHead(index) && Build<T>(world, index, end);
        }

        static bool Build<T>(MotionWorld world, int begin, int end) where T : class
        {
            int page = begin / MotionPage.Size;
            // Prepare starts at the head of the page built so far, which may be another kind of page:
            // a float page, or tracks of another type, that tweens of this type were appended to.
            // That page stays as it is.
            int head = world.Roots[begin];
            if (head < 0 || world.Data[head].Advance != MotionAdvance.Page || world.Data[head].State is not T) return false;
            if (page >= world.Pages.Length) Array.Resize(ref world.Pages, 1 + (world.RootCount - 1) / MotionPage.Size);
            ref var block = ref world.Pages[page];
            // A worker may be reading this page's timelines and values.
            PagePrecompute.Leave(world, ref block);
            block.Reset();
            int origin = begin - begin % MotionPage.Size;
            ref var first = ref world.Data[head];
            var firstTrack = (ValueTrack)first.State;
            // Tweens created since the last tick have not advanced yet. A page takes them from this tick
            // on only if it is built (Started is set then); otherwise Tick advances them on their own.
            bool fresh = !first.Started;
            // Timelines publish loop state per track; strings and vibration sample one clock per page.
            bool flexible = firstTrack.Flexible && !first.Timed;
            bool sparse = begin != origin, sharedProgress = true, sharedClock = true, compatible = true;
            int firstSlot = world.Roots[begin];
            double start = world.Times[world.Roots[begin]];
            double earliest = first.Duration;
            for (int i = begin + 1; i < end; i++)
            {
                int slot = world.Roots[i];
                if (slot < 0) { sparse = true; continue; }
                ref var other = ref world.Data[slot];
                fresh |= !other.Started;
                if (other.SpecialPlayback || other.Timed != first.Timed || other.TimeKind != first.TimeKind ||
                    other.Advance != MotionAdvance.Page || !ReferenceEquals(other.Setter, first.Setter) || !ReferenceEquals(first.Curve, other.Curve) ||
                    (first.Curve != null && first.Duration != other.Duration) ||
                    (first.Timed && (first.Ease != other.Ease || !world.Timings[firstSlot].SameClock(in world.Timings[slot]) ||
                        world.CompletedLoops(firstSlot) != world.CompletedLoops(slot))))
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
            // Bindings whose delays, loops, eases or start times differ, or that end at different
            // times, each sample their own timeline (UI and effects with staggered or looping tweens).
            // That includes tweens started together with different durations or eases: a page that
            // shares their clock stops at each one that ends and leaves it to Tick, while a timeline
            // page ends it in place (with 64,000 Vector3 tweens that end and are created again, about
            // 450 a frame went back to Tick).
            if ((!compatible || !sharedClock || !sharedProgress) && BuildTimeline<T>(world, ref block, begin, end, firstTrack))
                return true;
            block.Checked = true;
            block.Head = begin;
            block.End = end;
            if (!compatible || (sparse && !flexible)) return false;
            if (fresh)
                for (int i = begin; i < end; i++)
                {
                    int slot = world.Roots[i];
                    if (slot >= 0 && !world.Data[slot].Started) world.StartEarly(ref world.Data[slot], i);
                }
            sharedProgress &= sharedClock;
            var channels = block.Channels as ValueChannels<T> ?? new ValueChannels<T>();
            var valuePage = channels.ValuePage ??= firstTrack.CreatePage(MotionPage.Size);
            var curves = sharedProgress ? null : (channels.Curves ??= new FloatCurve[MotionPage.Size]);
            for (int i = begin; i < end; i++)
            {
                int slot = world.Roots[i];
                if (slot < 0) continue;
                ref var item = ref world.Data[slot];
                valuePage.Copy(i - origin, (ValueTrack)item.State, slot);
                if (curves != null)
                    curves[i - origin] = new FloatCurve { From = item.From, To = item.To,
                        Duration = item.Duration, Ease = item.Ease };
            }
            block.Channels = channels;
            block.Sparse = sparse;
            block.AcceptsHoles = flexible;
            block.Timeline = false;
            block.SharedProgress = sharedProgress;
            block.SharedEndpoints = false;
            block.SharedClock = sharedClock;
            block.SharedSetter = true;
            block.EarliestEnd = earliest;
            block.Compatible = true;
            return true;
        }

        // A page of float-component tracks (Vector2/3/4, Color) where each binding samples its own time,
        // delay and loops, as a float timeline page does (loop callbacks run from its write). Not for
        // AnimationCurves, special playback or another time kind: those stay with Tick.
        // Appends the roots from block.End to end to a timeline page, if each of them may join it.
        static bool Extend<T>(MotionWorld world, ref MotionPage block, int end) where T : class
        {
            if (block.Channels is not ValueChannels<T> channels || channels.ValuePage == null || channels.Timelines == null ||
                channels.Loops == null)
                return false;
            int reference = -1;
            for (int i = block.Head; i < block.End; i++)
                if (world.Roots[i] >= 0) { reference = world.Roots[i]; break; }
            if (reference < 0) return false;
            ref var first = ref world.Data[reference];
            bool sparse = false;
            for (int i = block.End; i < end; i++)
            {
                int slot = world.Roots[i];
                if (slot < 0) { sparse = true; continue; }
                if (!Joins(world, ref first, slot) || !((ValueTrack)world.Data[slot].State).Flexible) return false;
            }
            // A worker may be reading this page's timelines and values; its samples end at the old end,
            // so they are dropped (TryTake checks the epoch).
            PagePrecompute.Leave(world, ref block);
            block.Epoch++;
            int origin = block.Head - block.Head % MotionPage.Size;
            Copy(world, channels, origin, block.End, end);
            block.End = end;
            block.Sparse |= sparse;
            return true;
        }

        // Appends the root just created in slot to the timeline page at the end of the roots, or starts
        // that page with it, while its data and track are still in the cache: the first update after
        // creating many value tweens would otherwise copy each one there (Extend, BuildTimeline), after
        // creating them has left the cache. The root does not start here: the next tick that finds the
        // page starts it (StartFresh), as Copy would have. Otherwise the tick builds the page as before.
        internal static void Append<T>(MotionWorld world, int slot) where T : class
        {
            if (world.Updating || world.IsDisposed) return;
            int index = world.RootCount - 1;
            if (index < 0 || world.Roots[index] != slot) return;
            ref var item = ref world.Data[slot];
            if (item.Advance != MotionAdvance.Page || item.SpecialPlayback || item.Curve != null || item.Setter == null) return;
            int page = index / MotionPage.Size;
            int origin = page * MotionPage.Size;
            if (page >= world.Pages.Length)
            {
                if (index != origin) return;
                Array.Resize(ref world.Pages, Math.Max(page + 1, world.Pages.Length * 2));
            }
            ref var block = ref world.Pages[page];
            ValueChannels<T> channels;
            if (block.Checked)
            {
                if (!block.Compatible || block.Float || !block.Timeline || block.End != index ||
                    (channels = block.Channels as ValueChannels<T>) == null || channels.ValuePage == null ||
                    channels.Timelines == null || channels.Loops == null)
                    return;
                int reference = -1;
                for (int i = block.Head; i < block.End; i++)
                    if (world.Roots[i] >= 0) { reference = world.Roots[i]; break; }
                if (reference < 0 || !Joins(world, ref world.Data[reference], slot)) return;
                // A worker may be reading this page's timelines and values (none runs between ticks).
                PagePrecompute.Leave(world, ref block);
                block.Epoch++;
            }
            else
            {
                if (index != origin) return;
                var track = (ValueTrack)item.State;
                if (!track.Flexible) return;
                PagePrecompute.Leave(world, ref block);
                block.Reset();
                channels = block.Channels as ValueChannels<T> ?? new ValueChannels<T>();
                if ((channels.ValuePage ??= track.CreatePage(MotionPage.Size)) == null) return;
                channels.Timelines ??= new TimelineCurve[MotionPage.Size];
                channels.Loops ??= new int[MotionPage.Size];
                block.Channels = channels;
                block.Checked = true;
                block.Float = false;
                block.Head = index;
                block.Sparse = false;
                block.AcceptsHoles = true;
                block.SharedProgress = false;
                block.SharedEndpoints = false;
                block.SharedClock = false;
                block.SharedSetter = true;
                block.Timeline = true;
                block.EarliestEnd = double.PositiveInfinity;
                block.Compatible = true;
            }
            Copy(world, channels, origin, index, index + 1, false);
            block.End = index + 1;
            block.Fresh = true;
        }

        // Starts the roots of the page that were appended when they were created (Append), as Copy
        // starts the roots it copies during a tick.
        static void StartFresh(MotionWorld world, ref MotionPage block)
        {
            block.Fresh = false;
            var order = world.Roots;
            for (int i = block.Head; i < block.End; i++)
            {
                int slot = order[i];
                if (slot < 0) continue;
                ref var item = ref world.Data[slot];
                if (!item.Started) world.StartEarly(ref item, i);
            }
        }

        static bool Joins(MotionWorld world, ref MotionData first, int slot)
        {
            ref var other = ref world.Data[slot];
            return !(other.SpecialPlayback || other.TimeKind != first.TimeKind || other.Advance != MotionAdvance.Page ||
                !ReferenceEquals(other.Setter, first.Setter) || other.Curve != null);
        }

        // Copies the values and timelines of the roots from begin to end into a timeline page.
        static void Copy(MotionWorld world, ValueChannelsBase channels, int origin, int begin, int end, bool start = true)
        {
            var valuePage = channels.ValuePage;
            var timelines = channels.Timelines;
            var loops = channels.Loops;
            var owners = channels.Owners ??= new long[MotionPage.Size];
            var ahead = channels.Ahead;
            for (int i = begin; i < end; i++)
            {
                int slot = world.Roots[i];
                if (slot < 0) continue;
                ref var item = ref world.Data[slot];
                int at = i - origin;
                // A tween created since the last tick advances with the page from this tick on, as
                // Tick would advance it (MotionWorld.AdvanceIndividually).
                if (start && !item.Started) world.StartEarly(ref item, i);
                valuePage.Copy(at, (ValueTrack)item.State, slot);
                var curve = new TimelineCurve { Duration = item.Duration, From = 0f, To = 1f, Ease = item.Ease };
                loops[at] = 0;
                owners[at] = ValueChannelsBase.Owner(slot, world.States[slot].Version);
                ahead[at >> 6] &= ~(1UL << (at & 63));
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
                    // Not held by a page here: a page that held it was reset (FlushLoops).
                    loops[at] = world.States[slot].Loops;
                }
                timelines[at] = curve;
            }
        }

        static bool BuildTimeline<T>(MotionWorld world, ref MotionPage block, int begin, int end, ValueTrack firstTrack) where T : class
        {
            block.Checked = true;
            block.Float = false;
            block.Head = begin;
            if (!firstTrack.Flexible || end <= begin) return false;
            int origin = begin - begin % MotionPage.Size;
            ref var first = ref world.Data[world.Roots[begin]];
            bool sparse = begin != origin;
            for (int i = begin; i < end; i++)
            {
                int slot = world.Roots[i];
                if (slot < 0) { sparse = true; continue; }
                if (!Joins(world, ref first, slot)) return false;
            }
            var channels = block.Channels as ValueChannels<T> ?? new ValueChannels<T>();
            var valuePage = channels.ValuePage ??= firstTrack.CreatePage(MotionPage.Size);
            if (valuePage == null) return false;
            var timelines = channels.Timelines ??= new TimelineCurve[MotionPage.Size];
            channels.Loops ??= new int[MotionPage.Size];
            Copy(world, channels, origin, begin, end);
            block.Channels = channels;
            block.End = end;
            block.Sparse = sparse;
            block.AcceptsHoles = true;
            block.SharedProgress = false;
            block.SharedEndpoints = false;
            block.SharedClock = false;
            block.SharedSetter = true;
            block.Timeline = true;
            block.EarliestEnd = double.PositiveInfinity;
            block.Compatible = true;
            return true;
        }

        // The write loop of a timeline page, in root order: samples holds each binding's completed loops,
        // with the sign bit set while a skipped delay withholds its value; a binding marked in stops is
        // ended in place (Seek), the way Tick ends one. Values and samples start at index, sinks keep
        // their page offsets. A new loop count goes to the page (owner.Loops and owner.Ahead), not to
        // the node: the node reads it from there (MotionNode.CompletedLoops).
        internal static unsafe void WriteTimeline<TValue, TSink>(MotionWorld world, ref int index, int end, int origin, double clock,
            TValue* values, int valueBase, byte[] stops, int[] samples, int sampleBase, ValueChannelsBase owner, TSink[] sinks)
            where TValue : unmanaged
            where TSink : struct, IValueSink<TValue>
        {
            var published = owner.Loops;
            var ahead = owner.Ahead;
            owner.World = world;
            var order = world.Roots;
            var stamps = world.Times;
            long version = world.Revision;
            int begin = index, i = index;
            try
            {
                do
                {
                    world.AdvancedTo = i + 1;
                    int slot = order[i];
                    if (slot >= 0)
                    {
                        byte stop = stops[i - sampleBase];
                        // Most bindings only take their value (FloatCurveKernel.EvaluateTimelineComponents):
                        // stop 3 marks the ones with completed loops or a value a delay withholds.
                        if (stop == 0) sinks[i - origin].Write(values[i - valueBase]);
                        else if (stop != 3)
                        {
                            double time = stamps[slot] + clock;
                            bool on = stop == 2 && world.EndsPlainValue(slot)
                                ? EndPlain(world, slot, i, time, ref sinks[i - origin], values[i - valueBase], ref version, published, i - origin)
                                : FloatPages.End(world, slot, time, ref version);
                            if (!on)
                            {
                                i++;
                                break;
                            }
                        }
                        else
                        {
                            int sample = samples[i - sampleBase];
                            int completed = sample & int.MaxValue;
                            int at = i - origin;
                            int previous = published[at];
                            bool looped = false;
                            if (completed != previous)
                            {
                                published[at] = completed;
                                ahead[at >> 6] |= 1UL << (at & 63);
                                if (completed > previous && (world.States[slot].Flags & SlotFlags.LoopCallback) != 0) looped = true;
                            }
                            if (!looped)
                            {
                                if (sample >= 0) sinks[i - origin].Write(values[i - valueBase]);
                            }
                            else
                            {
                                int generation = world.States[slot].Version;
                                if (sample >= 0)
                                {
                                    try { sinks[i - origin].Write(values[i - valueBase]); }
                                    catch (Exception ex) { FloatPages.LoopWriteFailed(world, slot, generation, ex); }
                                }
                                FloatPages.LoopCompleted(world, slot, generation, version, completed);
                            }
                        }
                    }
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        // Ends an untimed binding that reached its end with nothing hooked to it, as FloatPages.EndPlain
        // does: writes the value Seek writes there and releases the motion without reading the node.
        // If the write throws or runs user code that changes the world, the node finishes as Seek would.
        static bool EndPlain<TValue, TSink>(MotionWorld world, int slot, int index, double time, ref TSink sink, TValue value,
            ref long version, int[] published, int at)
            where TSink : struct, IValueSink<TValue>
        {
            PageStats.CountSeek();
            // The page's count is the slot's while the page holds it (BeginPlainEnd sets the slot's).
            published[at] = 1;
            // A seek or a speed change from the setter moves the time base.
            double start = world.Times[slot];
            int generation = world.States[slot].Version;
            world.BeginPlainEnd(slot);
            bool failed = false;
            try { sink.Write(value); }
            catch (Exception ex)
            {
                MotionDispatcher.Report(ex);
                failed = true;
            }
            // The setter may also have hooked the motion (an await or a sequence that observes its end):
            // then Release, which notifies them, ends it.
            if (failed || world.Revision != version || world.Times[slot] != start || !world.EndsPlainValue(slot))
            {
                world.NodeAt(slot).FinishPlainEnd(failed, generation);
                return FloatPages.Settled(world, slot, ref version);
            }
            world.EndPlainTrack(slot, index, time);
            version = world.Revision;
            return true;
        }

        internal static void WriteValues<TValue, TSink>(MotionWorld world, ref int index, int end, double time, TValue[] values, TSink[] sinks)
            where TSink : struct, IValueSink<TValue>
        {
            int begin = index;
            long version = world.Revision;
            var order = world.Roots;
            // Commit each time immediately before its setter. Other handles may be read or changed there.
            int i = index;
            try
            {
                do
                {
                    world.AdvancedTo = i + 1;
                    int offset = i - begin;
                    sinks[offset].Write(values[offset]);
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        internal static void WriteStateValues<TValue, TState>(MotionWorld world, ref int index, int end, double time, TValue[] values, Sink1<TValue, TState>[] sinks)
        {
            var order = world.Roots;
            long version = world.Revision;
            int begin = index;
            int i = index;
            try
            {
                do
                {
                    world.AdvancedTo = i + 1;
                    int offset = i - begin;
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
            long version = world.Revision;
            int begin = index;
            int i = index;
            try
            {
                do
                {
                    world.AdvancedTo = i + 1;
                    int offset = i - begin;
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
            var order = world.Roots;
            int i = index;
            try
            {
                do
                {
                    world.AdvancedTo = i + 1;
                    int slot = order[i];
                    if (slot >= 0)
                    {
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
            var order = world.Roots;
            int i = index;
            try
            {
                do
                {
                    world.AdvancedTo = i + 1;
                    int slot = order[i];
                    if (slot >= 0)
                    {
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
            var order = world.Roots;
            int i = index;
            try
            {
                do
                {
                    world.AdvancedTo = i + 1;
                    int slot = order[i];
                    if (slot >= 0)
                    {
                        ref var sink = ref sinks[i - origin];
                        sink.Setter(values[i - begin], sink.State1);
                    }
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        // Samples count roots from index at their own times. Returns how many precede the first one that ends.
        // gather: from and to are read by slot (ValueStore), not from index.
        internal static unsafe int SampleStaggered(MotionWorld world, float* from, float* to, float* values, FloatCurve* curves, double* clock,
            int index, int count, int components, double dt, bool gather = false)
        {
            fixed (int* order = world.Roots)
            fixed (double* stamps = world.Times)
                return FloatCurveKernel.InterpolateComponentsStaggered(from, to, values, curves, order + index, stamps, clock,
                    dt, count, components, gather ? 1 : 0);
        }
    }
}
