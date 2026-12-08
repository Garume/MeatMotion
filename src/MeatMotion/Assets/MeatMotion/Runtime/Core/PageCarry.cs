using System;

namespace MeatMotion
{
    // Carries float pages through Compact. Compact moves the live roots left over the holes, so
    // every page after the first hole changes its roots; building each page again reads every
    // binding's MotionData, which in a world of tens of thousands of motions misses the cache for
    // almost every binding. A page whose bindings each sample their own time (a staggered page or
    // a timeline page) already holds what the page run reads about them, in root order, so the new
    // page is copied from the pages its roots come from instead.
    //
    // This is the use case: tweens that end on their own at different times and are created again,
    // such as UI or effects that keep starting short tweens. Their holes start Compact every few
    // frames, and building every page again made those frames several times longer than the others.
    //
    // A new page takes the bindings of one or more old pages only if they would run the same way
    // together: the same kind of page and time kind, and no AnimationCurve or roots left to Tick.
    // What they share (setter, start time, duration and easing, endpoints) is what all of them
    // share. Any root that its old page did not hold ends the new page there; Find extends the
    // page or builds it again when Tick reaches it, as after any other change.
    internal sealed class PageCarry
    {
        // Pages carried so far, for tests.
        internal static long Carried;
        MotionPage[] old = Array.Empty<MotionPage>();
        int firstPage;

        // The page being written and what it shares so far.
        int page = -1, count;
        bool closed, timeline, loopKernel, sharedSetter, sharedClock, sharedProgress, sharedEndpoints;
        MotionTimeKind timeKind;
        Delegate setter;
        double start, duration, earliest;
        Easing ease;
        float first, last;
        FloatChannels channels;

        // The old page the current root comes from.
        int source = -1;
        Delegate[] sourceSetters;
        Delegate sourceSetter;

        internal void Begin(MotionWorld world, int first, int last)
        {
            firstPage = first;
            int length = last - first + 1;
            if (old.Length < length) old = new MotionPage[Math.Max(length, old.Length * 2)];
            for (int p = first; p <= last; p++)
                old[p - first] = p < world.Pages.Length ? world.Pages[p] : default;
            page = -1;
            source = -1;
        }

        // The roots from read to read + length move to write (write <= read). They are all live and
        // stay in one old page and one new page (MotionWorld.Compact); their slots are already at
        // their new place in Roots.
        internal void Move(MotionWorld world, int read, int write, int length)
        {
            int target = write / MotionPage.Size;
            if (target != page)
            {
                Finish(world);
                Open(world, target);
            }
            if (closed) return;
            int p = read / MotionPage.Size;
            ref var block = ref old[p - firstPage];
            // Roots after the old page's end had not joined it: the new page ends before them.
            int n = Math.Min(read + length, block.End) - read;
            if (p != source && !Enter(world, ref block, p, world.Roots[write]) || read < block.Head || n <= 0)
            {
                closed = true;
                return;
            }
            var held = (FloatChannels)block.Channels;
            int at = read % MotionPage.Size, here = write % MotionPage.Size;
            // The old and the new page may be the same: Array.Copy moves overlapping ranges.
            Array.Copy(held.Targets, at, channels.Targets, here, n);
            if (!sharedSetter)
            {
                if (sourceSetters != null) Array.Copy(sourceSetters, at, channels.Setters, here, n);
                else
                    for (int i = here; i < here + n; i++)
                        channels.Setters[i] = sourceSetter;
            }
            if (timeline)
            {
                Array.Copy(held.Timelines, at, channels.Timelines, here, n);
                Array.Copy(held.Loops, at, channels.Loops, here, n);
            }
            else Array.Copy(held.Curves, at, channels.Curves, here, n);
            count = here + n;
            if (n < length) closed = true;
        }

        // Stores the last page written and resets the pages after it, up to last.
        internal void End(MotionWorld world, int last)
        {
            int written = page;
            Finish(world);
            for (int p = Math.Max(written + 1, firstPage); p <= last && p < world.Pages.Length; p++)
                world.Pages[p].Reset();
            Array.Clear(old, 0, Math.Min(old.Length, last - firstPage + 1));
            channels = null;
            sourceSetters = null;
            sourceSetter = setter = null;
        }

        void Open(MotionWorld world, int target)
        {
            page = target;
            count = 0;
            source = -1;
            closed = target >= world.Pages.Length;
            channels = null;
            if (!closed) channels = world.Pages[target].Channels as FloatChannels ?? new FloatChannels(MotionPage.Size);
        }

        // Whether the roots of old page p can join the page being written; slot is the first of them.
        bool Enter(MotionWorld world, ref MotionPage block, int p, int slot)
        {
            // A page with per-binding speeds is built again instead (FloatChannels.Speeds is not carried).
            if (!block.Checked || !block.Compatible || !block.Float || !block.AcceptsHoles || block.HasExceptions || block.Scaled ||
                !(block.Channels is FloatChannels held))
                return false;
            if (block.Timeline ? !block.LoopKernel || held.Timelines == null || held.Loops == null : held.Curves == null)
                return false;
            ref var item = ref world.Data[slot];
            if (item.Curve != null) return false;
            var shared = block.SharedSetter ? item.Setter : null;
            if (count == 0)
            {
                timeline = block.Timeline;
                loopKernel = block.LoopKernel;
                timeKind = item.TimeKind;
                sharedSetter = block.SharedSetter;
                setter = shared;
                sharedClock = block.SharedClock;
                start = world.Times[slot];
                sharedProgress = block.SharedProgress;
                duration = item.Duration;
                ease = item.Ease;
                sharedEndpoints = block.SharedEndpoints;
                first = item.From;
                last = item.To;
                earliest = block.EarliestEnd;
                if (!sharedSetter) channels.Setters ??= new Delegate[MotionPage.Size];
                if (timeline)
                {
                    channels.Timelines ??= new TimelineCurve[MotionPage.Size];
                    channels.Loops ??= new int[MotionPage.Size];
                }
                else channels.Curves ??= new FloatCurve[MotionPage.Size];
            }
            else
            {
                if (block.Timeline != timeline || block.LoopKernel != loopKernel || item.TimeKind != timeKind) return false;
                if (sharedSetter && !(block.SharedSetter && ReferenceEquals(shared, setter)))
                {
                    // The bindings so far share a setter that these do not.
                    channels.Setters ??= new Delegate[MotionPage.Size];
                    for (int i = 0; i < count; i++) channels.Setters[i] = setter;
                    sharedSetter = false;
                }
                sharedClock &= block.SharedClock && world.Times[slot] == start;
                sharedProgress &= block.SharedProgress && item.Duration == duration && item.Ease == ease;
                sharedEndpoints &= block.SharedEndpoints && BitConverter.SingleToInt32Bits(item.From) == BitConverter.SingleToInt32Bits(first)
                    && BitConverter.SingleToInt32Bits(item.To) == BitConverter.SingleToInt32Bits(last);
                earliest = Math.Min(earliest, block.EarliestEnd);
            }
            source = p;
            sourceSetters = block.SharedSetter ? null : held.Setters;
            sourceSetter = shared;
            return true;
        }

        void Finish(MotionWorld world)
        {
            if (page < 0 || page >= world.Pages.Length) return;
            ref var block = ref world.Pages[page];
            if (count == 0)
            {
                block.Reset();
                return;
            }
            // Every root of the old pages has been read: a new page only takes roots from its own
            // page and the pages after it, and reads each before it is overwritten.
            Array.Clear(channels.Targets, count, MotionPage.Size - count);
            if (channels.Setters != null) Array.Clear(channels.Setters, count, MotionPage.Size - count);
            Array.Clear(channels.Exceptions, 0, channels.Exceptions.Length);
            int origin = page * MotionPage.Size;
            Carried++;
            block = new MotionPage
            {
                Channels = channels,
                Epoch = block.Epoch + 1,
                Checked = true,
                Compatible = true,
                Float = true,
                AcceptsHoles = true,
                Head = origin,
                End = origin + count,
                SharedProgress = sharedProgress,
                SharedEndpoints = sharedEndpoints,
                SharedClock = sharedClock,
                SharedSetter = sharedSetter,
                Timeline = timeline,
                LoopKernel = loopKernel,
                EarliestEnd = earliest,
            };
        }
    }
}
