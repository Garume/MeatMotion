using System;
using MeatMotion.Adapters;
using Unity.Collections.LowLevel.Unsafe;

namespace MeatMotion
{
    // The page loops call Write once per target: the sinks ask for inlining so that Mono, which does
    // not always inline on its own, calls the setter directly from the loop.
    internal interface IValueSink<TValue> { void Write(TValue value); }

    internal struct EmptySink<TValue> : IValueSink<TValue> { public void Write(TValue value) { } }

    internal struct Sink0<TValue> : IValueSink<TValue>
    {
        internal Action<TValue> Setter;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Write(TValue value) => Setter(value);
    }

    internal interface IPageWriter<TValue, TSink>
    {
        void WritePage(MotionWorld world, ref int index, int end, double time, TValue[] values, TSink[] sinks);
        void WritePageAt(MotionWorld world, ref int index, int end, int origin, double[] clock, TValue[] values, TSink[] sinks);
    }

    internal struct Sink1<TValue, T1> : IValueSink<TValue>, IPageWriter<TValue, Sink1<TValue, T1>>
    {
        internal Action<TValue, T1> Setter;
        internal T1 State1;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Write(TValue value) => Setter(value, State1);

        public void WritePage(MotionWorld world, ref int index, int end, double time, TValue[] values, Sink1<TValue, T1>[] sinks)
            => ValuePages.WriteStateValues(world, ref index, end, time, values, sinks);

        public void WritePageAt(MotionWorld world, ref int index, int end, int origin, double[] clock, TValue[] values,
            Sink1<TValue, T1>[] sinks)
            => ValuePages.WriteStateValuesAt(world, ref index, end, origin, clock, values, sinks);
    }

    // A setter with a class target, stored as Action<TValue, object> like float bindings store theirs.
    // The track type then depends only on the value, so one track per slot serves every target type,
    // can be made when storage is reserved, and runs unshared generic code on Mono.
    internal struct SinkObj<TValue> : IValueSink<TValue>, IPageWriter<TValue, SinkObj<TValue>>
    {
        internal Action<TValue, object> Setter;
        internal object State;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Write(TValue value) => Setter(value, State);

        public void WritePage(MotionWorld world, ref int index, int end, double time, TValue[] values, SinkObj<TValue>[] sinks)
            => ValuePages.WriteObjectValues(world, ref index, end, time, values, sinks);

        public void WritePageAt(MotionWorld world, ref int index, int end, int origin, double[] clock, TValue[] values,
            SinkObj<TValue>[] sinks)
            => ValuePages.WriteObjectValuesAt(world, ref index, end, origin, clock, values, sinks);
    }

    internal struct Sink2<TValue, T1, T2> : IValueSink<TValue>
    {
        internal Action<TValue, T1, T2> Setter;
        internal T1 State1;
        internal T2 State2;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Write(TValue value) => Setter(value, State1, State2);
    }

    internal struct Sink3<TValue, T1, T2, T3> : IValueSink<TValue>
    {
        internal Action<TValue, T1, T2, T3> Setter;
        internal T1 State1;
        internal T2 State2;
        internal T3 State3;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Write(TValue value) => Setter(value, State1, State2, State3);
    }

    // A slot's value binding: a ValueTrack<...> object of its own, or the world's ValueStore<...> of the
    // value type, which keeps the bindings of every slot in one array (MotionData.Stored). The methods
    // that concern one binding take its slot; a track of its own ignores it.
    internal abstract class ValueTrack
    {
        internal abstract void Describe(MotionDebugger.TrackingState state);
        internal abstract ValuePage CreatePage(int capacity);
        internal abstract void SampleSkipped(int slot, float progress);
        internal abstract void Clear(int slot);
        // MotionData.ApplyProgress for a binding in a store.
        internal virtual void WriteAt(int slot, float progress) { }
        // Reserved storage (MotionWorld.PrepareTracks): a store grows to capacity and returns true;
        // tracks of their own return false and are made one per slot.
        internal virtual bool Reserve(MotionWorld world, int capacity) => false;
        // Whether a page of this track may hold removed roots and differing start times.
        internal abstract bool Flexible { get; }
        internal abstract void Advance(MotionWorld world, ref int index, int count, double dt);
        // Packs tweens created since the last tick into their page before the update (ValuePages.Prepare).
        internal abstract void Prepare(MotionWorld world, int index, int end);
    }

    internal abstract class ValuePage
    {
        internal abstract void Copy(int index, ValueTrack track, int slot);
        internal abstract void Clear();
        internal virtual void ClearAt(int index) { }
        internal abstract void Advance(MotionWorld world, ref int index, int end, double time, float progress, FloatCurve[] varied);
        // Starts anywhere in the page and skips removed roots. With curves, each root advances
        // from its own time by dt; otherwise all share time and progress. Stops before the first
        // root that leaves its in-progress range, and returns false, having changed nothing, when
        // that is the first one.
        internal virtual bool AdvanceFlexible(MotionWorld world, ref int index, int end, int origin, double time, float progress,
            FloatCurve[] varied, double dt) => false;
        // A timeline page (ValuePages.Build): every binding samples its own time, delay and loops, and
        // one that ends is ended in place. Returns false when this page cannot sample that way.
        internal virtual bool AdvanceTimeline(MotionWorld world, ref MotionPage block, ref int index, int end, int origin,
            double step, double clock) => false;
        // The page's start and end values as float components, for a page whose values interpolate
        // component by component; returns how many components a value has, or 0. gather: the arrays
        // hold every slot's values (ValueStore) and are read by slot rather than by place in the page.
        internal virtual int ComponentArrays(out Array from, out Array to, out bool gather)
        {
            from = to = null;
            gather = false;
            return 0;
        }
        // For PageCarry: an empty page like this one, and copying n bindings of a page like this one.
        internal virtual ValuePage CreateEmpty() => null;
        internal virtual bool CopyFrom(ValuePage source, int from, int to, int n) => false;
    }

#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Immutable.
#endif
    [Unity.IL2CPP.CompilerServices.Il2CppSetOption(Unity.IL2CPP.CompilerServices.Option.ArrayBoundsChecks, false)]
    internal sealed class ValueTrack<TValue, TOptions, TAdapter, TSink> : ValueTrack
        where TValue : unmanaged
        where TOptions : unmanaged, IMotionOptions
        where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
        where TSink : struct, IValueSink<TValue>
    {
        internal override void Describe(MotionDebugger.TrackingState state) => state.SetTypes<TValue, TOptions, TAdapter>();
        // The slot that holds the track (MotionWorld.Tracks): a track stays with its slot.
        internal MotionWorld World;
        internal int Slot;
        internal TValue From, To;
        internal TOptions Options;
        internal TSink Sink;
        internal static readonly bool ProgressOnly = typeof(IProgressOnlyAdapter).IsAssignableFrom(typeof(TAdapter));
        static readonly bool Vibrates = typeof(IVibrationAdapter).IsAssignableFrom(typeof(TAdapter));
        static readonly bool FixedString = typeof(IFixedStringAdapter).IsAssignableFrom(typeof(TAdapter));
        internal static readonly bool Pure = ProgressOnly || Vibrates || FixedString;
        static readonly bool Components = typeof(IFloatComponents).IsAssignableFrom(typeof(TAdapter));
        // Other tracks advance as float bindings whose setter evaluates the adapter.
        internal static readonly bool Paged = FixedString || Components || Vibrates;
        internal override bool Flexible => Components && !Vibrates && !FixedString;
        // Tracks a timeline page takes when they are created (ValuePages.Append).
        internal static readonly bool Appends = Components && !Vibrates && !FixedString;
        internal override void Advance(MotionWorld world, ref int index, int count, double dt)
            => ValuePages.Advance<ValueTrack<TValue, TOptions, TAdapter, TSink>>(world, ref index, count, dt);
        internal override void Prepare(MotionWorld world, int index, int end)
            => ValuePages.Prepare<ValueTrack<TValue, TOptions, TAdapter, TSink>>(world, index, end);
        internal static readonly Func<ValueTrack> Create = () => new ValueTrack<TValue, TOptions, TAdapter, TSink>();
        internal static readonly Action<float, ValueTrack<TValue, TOptions, TAdapter, TSink>> Write = (progress, track) =>
        {
            var sink = track.Sink;
            sink.Write(track.Evaluate(progress));
        };

        TValue Evaluate(float progress)
        {
            var context = new MotionEvaluationContext { Progress = progress, Time = ProgressOnly ? 0 : World.Elapsed(Slot) };
            return default(TAdapter).Evaluate(ref From, ref To, ref Options, in context);
        }

        internal override void SampleSkipped(int slot, float progress)
        {
            if (!Pure) Evaluate(progress);
        }

        internal override void Clear(int slot) => Sink = default;

        internal static ValuePage NewStorePage(int capacity, TValue[] samples, ValueStore<TValue, TOptions, TAdapter, TSink> store) =>
            new ComponentPage(capacity, samples, store);

        internal override ValuePage CreatePage(int capacity) =>
            FixedString ? new StringPage(capacity) : Components || Vibrates
                ? new ComponentPage(capacity, World.GetValueSamples<TValue>()) : null;

        sealed class StringPage : ValuePage
        {
            readonly TValue[] starts, ends, output;
            readonly TSink[] sinks;
            readonly StringOptions[] options;
            readonly StringInterpolation.Cache[] caches;
            StringInterpolation.RichTable richText;

            internal StringPage(int capacity)
            {
                starts = new TValue[capacity];
                ends = new TValue[capacity];
                output = new TValue[capacity];
                sinks = new TSink[capacity];
                options = new StringOptions[capacity];
                caches = new StringInterpolation.Cache[capacity];
            }

            internal override unsafe void Copy(int index, ValueTrack source, int slot)
            {
                var track = (ValueTrack<TValue, TOptions, TAdapter, TSink>)source;
                starts[index] = track.From;
                ends[index] = track.To;
                sinks[index] = track.Sink;
                options[index] = UnsafeUtility.As<TOptions, StringOptions>(ref track.Options);
                caches[index] = default;
                if (index == 0) richText?.Reset();
                if (options[index].RichTextEnabled)
                {
                    richText ??= new StringInterpolation.RichTable();
                    fixed (TValue* a = &starts[index], b = &ends[index])
                    {
                        caches[index].StartTags = richText.Add((byte*)a + 2, *(ushort*)a);
                        caches[index].EndTags = richText.Add((byte*)b + 2, *(ushort*)b);
                    }
                }
            }

            internal override void Clear() => Array.Clear(sinks, 0, sinks.Length);

            internal override unsafe void Advance(MotionWorld world, ref int index, int end, double time, float progress, FloatCurve[] varied)
            {
                fixed (TValue* a = starts, b = ends, values = output)
                fixed (StringOptions* settings = options)
                fixed (StringInterpolation.Cache* state = caches)
                fixed (StringInterpolation.Segment* segments = richText?.Segments)
                fixed (ushort* offsets = richText?.Offsets)
                fixed (FloatCurve* curves = varied)
                    StringInterpolation.SamplePage((byte*)a, (byte*)b, (byte*)values, sizeof(TValue), end - index,
                        settings, state, segments, offsets, curves, progress, time);
                ValuePages.WriteValues(world, ref index, end, time, output, sinks);
            }
        }

#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Immutable.
#endif
        sealed class ComponentPage : ValuePage
        {
            readonly TValue[] starts, ends, output;
            readonly TSink[] sinks;
            readonly VibrationParameters[] vibration;
            // A page of a store's bindings (ValueStore.CreatePage) reads their start and end values from
            // the store by slot instead of keeping copies: starts and ends are null.
            readonly ValueStore<TValue, TOptions, TAdapter, TSink> store;
            // Resolve the typed write loop once per closed sink type, outside the per-target loop.
            static readonly IPageWriter<TValue, TSink> Writer = (object)default(TSink) as IPageWriter<TValue, TSink>;
            PerlinCell[] perlin;
            bool sharedEnvelope;

            internal ComponentPage(int capacity, TValue[] samples, ValueStore<TValue, TOptions, TAdapter, TSink> store = null)
            {
                this.store = store;
                if (store == null)
                {
                    starts = new TValue[capacity];
                    ends = new TValue[capacity];
                }
                output = samples;
                sinks = new TSink[capacity];
                if (Vibrates) vibration = new VibrationParameters[capacity];
            }

            internal override void Copy(int i, ValueTrack source, int slot)
            {
                if (store != null)
                {
                    sinks[i] = store.Sinks[slot];
                    return;
                }
                var track = (ValueTrack<TValue, TOptions, TAdapter, TSink>)source;
                starts[i] = track.From;
                ends[i] = track.To;
                sinks[i] = track.Sink;
                if (vibration != null)
                {
                    vibration[i] = typeof(TOptions) == typeof(PunchOptions)
                        ? new VibrationParameters(UnsafeUtility.As<TOptions, PunchOptions>(ref track.Options))
                        : new VibrationParameters(UnsafeUtility.As<TOptions, ShakeOptions>(ref track.Options));
                    sharedEnvelope = i == 0 || sharedEnvelope && vibration[i].SameEnvelope(in vibration[0]);
                    if (vibration[i].Noise == NoiseSource.Perlin)
                    {
                        perlin ??= new PerlinCell[sinks.Length];
                        perlin[i].Column = float.NaN;
                    }
                }
            }

            internal override void Clear() => Array.Clear(sinks, 0, sinks.Length);
            internal override void ClearAt(int index) => sinks[index] = default;

            internal override unsafe bool AdvanceFlexible(MotionWorld world, ref int index, int end, int origin, double time,
                float progress, FloatCurve[] varied, double dt)
            {
                if (vibration != null) return false;
                int components = sizeof(TValue) / sizeof(float);
                int offset = index - origin, count = end - index;
                var clock = world.ClockSamples;
                bool gather = store != null;
                // From the store: the values of every slot, read by slot.
                int at = gather ? 0 : offset;
                fixed (TValue* a = gather ? store.From : starts, b = gather ? store.To : ends, values = output)
                fixed (double* cursor = clock)
                {
                    if (varied == null)
                    {
                        if (gather)
                            fixed (int* order = world.Roots)
                                FloatCurveKernel.InterpolateComponentsGathered((float*)a, (float*)b, (float*)values, order + index,
                                    count, components, progress);
                        else
                            FloatCurveKernel.InterpolateComponents((float*)(a + offset), (float*)(b + offset), (float*)values,
                                count * components, progress);
                        for (int i = 0; i < count; i++) cursor[i] = time;
                    }
                    else
                    {
                        int usable;
                        fixed (FloatCurve* curves = varied)
                            usable = ValuePages.SampleStaggered(world, (float*)(a + at), (float*)(b + at), (float*)values,
                                curves + offset, cursor, index, count, components, dt, gather);
                        if (usable == 0) return false;
                        // The tracks after one that ends are sampled again once Tick has ended it.
                        end = index + usable;
                    }
                }
                if (Writer != null) Writer.WritePageAt(world, ref index, end, origin, clock, output, sinks);
                else ValuePages.WriteValuesAt(world, ref index, end, origin, clock, output, sinks);
                return true;
            }

            internal override ValuePage CreateEmpty() => vibration != null ? null : new ComponentPage(sinks.Length, output, store);

            internal override bool CopyFrom(ValuePage source, int from, int to, int n)
            {
                if (vibration != null || source is not ComponentPage page || page.vibration != null || page.store != store) return false;
                // The pages may be the same: the new place is never after the old one (PageCarry.Shift).
                if (store == null)
                {
                    PageCarry.Shift(page.starts, from, starts, to, n);
                    PageCarry.Shift(page.ends, from, ends, to, n);
                }
                PageCarry.Shift(page.sinks, from, sinks, to, n);
                return true;
            }

            internal override int ComponentArrays(out Array from, out Array to, out bool gather)
            {
                gather = store != null;
                if (vibration != null)
                {
                    from = to = null;
                    return 0;
                }
                from = gather ? store.From : starts;
                to = gather ? store.To : ends;
                return UnsafeUtility.SizeOf<TValue>() / sizeof(float);
            }

            internal override unsafe bool AdvanceTimeline(MotionWorld world, ref MotionPage block, ref int index, int end, int origin,
                double step, double clock)
            {
                if (vibration != null) return false;
                var channels = (ValueChannelsBase)block.Channels;
                if (PagePrecompute.TryTake(world, ref block, PagePrecompute.ValueTimeline, step))
                {
                    // The workers' samples: values from the page's origin, loops and stops by root index.
                    var buffers = world.Precomputed;
                    ValuePages.WriteTimeline(world, ref index, end, origin, clock, (TValue*)(buffers.ComponentsPtr + origin * 4), origin,
                        buffers.Stop, buffers.Loops, 0, channels, sinks);
                    return true;
                }
                int components = sizeof(TValue) / sizeof(float);
                int offset = index - origin, count = end - index;
                var stops = world.StopSamples;
                var samples = world.LoopSamples;
                bool gather = store != null;
                int at = gather ? 0 : offset;
                fixed (TValue* a = gather ? store.From : starts, b = gather ? store.To : ends, values = output)
                {
                    fixed (TimelineCurve* curves = channels.Timelines)
                    fixed (int* order = world.Roots)
                    fixed (double* stamps = world.Times)
                    fixed (int* loops = samples)
                    fixed (byte* stop = stops)
                        FloatCurveKernel.EvaluateTimelineComponents(curves + offset, order + index, stamps, (float*)(a + at),
                            (float*)(b + at), (float*)values, loops, stop, count, components, clock, gather ? 1 : 0);
                    ValuePages.WriteTimeline(world, ref index, end, origin, clock, values, index, stops, samples, index, channels, sinks);
                }
                return true;
            }

            internal override unsafe void Advance(MotionWorld world, ref int index, int end, double time, float progress, FloatCurve[] varied)
            {
                int components = sizeof(TValue) / sizeof(float);
                if (store != null)
                {
                    AdvanceStored(world, index, end, time, progress, varied, components);
                    if (Writer != null) Writer.WritePage(world, ref index, end, time, output, sinks);
                    else ValuePages.WriteValues(world, ref index, end, time, output, sinks);
                    return;
                }
                fixed (TValue* a = starts, b = ends, values = output)
                {
                    if (vibration != null)
                    {
                        fixed (FloatCurve* curves = varied)
                        fixed (VibrationParameters* parameters = vibration)
                        fixed (PerlinCell* cells = perlin)
                            VibrationKernel.Sample((float*)a, (float*)b, (float*)values, parameters, cells, curves,
                                end - index, components, time, progress, sharedEnvelope ? 1 : 0);
                    }
                    else if (varied == null)
                        FloatCurveKernel.InterpolateComponents((float*)a, (float*)b, (float*)values, (end - index) * components, progress);
                    else
                        fixed (FloatCurve* curves = varied)
                            FloatCurveKernel.InterpolateComponentsVaried((float*)a, (float*)b, (float*)values, curves, time, end - index,
                                components, null);
                }
                if (Writer != null) Writer.WritePage(world, ref index, end, time, output, sinks);
                else ValuePages.WriteValues(world, ref index, end, time, output, sinks);
            }

            // Advance for a page of a store's bindings: the start and end values are read by slot.
            unsafe void AdvanceStored(MotionWorld world, int index, int end, double time, float progress, FloatCurve[] varied, int components)
            {
                fixed (TValue* a = store.From, b = store.To, values = output)
                fixed (int* order = world.Roots)
                {
                    if (varied == null)
                        FloatCurveKernel.InterpolateComponentsGathered((float*)a, (float*)b, (float*)values, order + index, end - index,
                            components, progress);
                    else
                        fixed (FloatCurve* curves = varied)
                            FloatCurveKernel.InterpolateComponentsVaried((float*)a, (float*)b, (float*)values, curves, time, end - index,
                                components, order + index);
                }
            }
        }
    }

    // The bindings of one value type in one world, by slot, for the types a timeline page takes when
    // they are created (ValueTrack<...>.Appends): one array instead of an object per binding, which a
    // garbage collection would have to trace and, under CoreCLR, move.
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Ids of closed types, and an unbound prototype.
#endif
    [Unity.IL2CPP.CompilerServices.Il2CppSetOption(Unity.IL2CPP.CompilerServices.Option.ArrayBoundsChecks, false)]
    internal sealed class ValueStore<TValue, TOptions, TAdapter, TSink> : ValueTrack
        where TValue : unmanaged
        where TOptions : unmanaged, IMotionOptions
        where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
        where TSink : struct, IValueSink<TValue>
    {
        // By slot. Pages of the store read From and To from here (ComponentPage in store mode).
        internal TValue[] From = Array.Empty<TValue>(), To = Array.Empty<TValue>();
        internal TOptions[] Options = Array.Empty<TOptions>();
        internal TSink[] Sinks = Array.Empty<TSink>();
        readonly MotionWorld world;
        static readonly int Id = MotionWorld.NextStoreId();
        // Reserved storage of this type (MotionBuilder.ReservedTrack) passes this to PrepareTracks.
        internal static readonly ValueStore<TValue, TOptions, TAdapter, TSink> Prototype = new(null);
        // Stands for the binding's setter in MotionData.Setter, where pages compare setters.
        internal static readonly Action<float, object> Marker = (progress, store) => { };

        ValueStore(MotionWorld world) => this.world = world;

        internal static ValueStore<TValue, TOptions, TAdapter, TSink> For(MotionWorld world)
        {
            var stores = world.Stores;
            if (Id < stores.Length && stores[Id] != null) return UnsafeUtility.As<object, ValueStore<TValue, TOptions, TAdapter, TSink>>(ref stores[Id]);
            var store = new ValueStore<TValue, TOptions, TAdapter, TSink>(world);
            world.AddStore(Id, store);
            return store;
        }

        internal void Set(int slot, in TValue from, in TValue to, in TOptions options, in TSink sink)
        {
            if (slot >= Sinks.Length) Grow(slot + 1);
            From[slot] = from;
            To[slot] = to;
            Options[slot] = options;
            Sinks[slot] = sink;
        }

        void Grow(int capacity)
        {
            int length = Math.Max(capacity, Math.Max(16, Sinks.Length * 2));
            Array.Resize(ref From, length);
            Array.Resize(ref To, length);
            Array.Resize(ref Options, length);
            Array.Resize(ref Sinks, length);
        }

        internal override bool Reserve(MotionWorld target, int capacity)
        {
            var store = For(target);
            if (store.Sinks.Length < capacity) store.Grow(capacity);
            return true;
        }

        internal override void Describe(MotionDebugger.TrackingState state) => state.SetTypes<TValue, TOptions, TAdapter>();
        internal override ValuePage CreatePage(int capacity) =>
            ValueTrack<TValue, TOptions, TAdapter, TSink>.NewStorePage(capacity, world.GetValueSamples<TValue>(), this);
        internal override bool Flexible => true;
        internal override void Advance(MotionWorld target, ref int index, int count, double dt)
            => ValuePages.Advance<ValueStore<TValue, TOptions, TAdapter, TSink>>(target, ref index, count, dt);
        internal override void Prepare(MotionWorld target, int index, int end)
            => ValuePages.Prepare<ValueStore<TValue, TOptions, TAdapter, TSink>>(target, index, end);

        TValue Evaluate(int slot, float progress)
        {
            var context = new MotionEvaluationContext
            {
                Progress = progress,
                Time = ValueTrack<TValue, TOptions, TAdapter, TSink>.ProgressOnly ? 0 : world.Elapsed(slot)
            };
            return default(TAdapter).Evaluate(ref From[slot], ref To[slot], ref Options[slot], in context);
        }

        internal override void WriteAt(int slot, float progress)
        {
            // A copy: the setter may schedule into this store and move its array.
            var sink = Sinks[slot];
            sink.Write(Evaluate(slot, progress));
        }

        internal override void SampleSkipped(int slot, float progress)
        {
            if (!ValueTrack<TValue, TOptions, TAdapter, TSink>.Pure) Evaluate(slot, progress);
        }

        internal override void Clear(int slot)
        {
            if (slot < Sinks.Length) Sinks[slot] = default;
        }
    }
}
