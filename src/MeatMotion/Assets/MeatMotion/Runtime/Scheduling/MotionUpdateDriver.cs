using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.LowLevel;
using Loop = UnityEngine.PlayerLoop;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MeatMotion.UI")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MeatMotion.Editor")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MeatMotion.Integrations.UniTask")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MeatMotion.Tests.PlayMode")]

namespace MeatMotion
{
    public static class MotionLoopRunners
    {
        public struct Initialization { }
        public struct EarlyUpdate { }
        public struct FixedUpdate { }
        public struct PreUpdate { }
        public struct Update { }
        public struct PreLateUpdate { }
        public struct PostLateUpdate { }
        public struct TimeUpdate { }
    }

    [AddComponentMenu("")]
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // EndSession resets the clocks. AfterTick keeps its subscribers.
#endif
    public sealed class MotionUpdateDriver : MonoBehaviour
    {
        sealed class PhaseClock
        {
            readonly bool fixedStep, editor;
            internal MotionWorld World;
            internal void StartClock() => Read(out scaled, out unscaled, out realtime);
            double scaled, unscaled, realtime;

            internal PhaseClock(bool fixedStep = false, bool editor = false)
            {
                this.fixedStep = fixedStep;
                this.editor = editor;
            }

            void Read(out double s, out double u, out double r)
            {
                r = Time.realtimeSinceStartupAsDouble;
#if UNITY_EDITOR
                if (editor) { s = u = UnityEditor.EditorApplication.timeSinceStartup; return; }
#endif
                s = fixedStep ? Time.fixedTimeAsDouble : Time.timeAsDouble;
                u = fixedStep ? Time.fixedUnscaledTimeAsDouble : Time.unscaledTimeAsDouble;
            }

            internal void Run()
            {
                if (World == null || World.IsDisposed) return;
                Read(out double s, out double u, out double r);
                double ds = s - scaled, du = u - unscaled, dr = r - realtime;
                scaled = s; unscaled = u; realtime = r;
                World.TickClocks(ds, du, dr);
            }

            internal void Clear()
            {
                if (World == null || World.IsDisposed) return;
                World.ResetWithoutCallbacks();
                Read(out scaled, out unscaled, out realtime);
            }

        }

        sealed class Phase
        {
            readonly bool fixedStep, editor, eager;
            readonly Dictionary<Type, PhaseClock> byType = new Dictionary<Type, PhaseClock>();
            // Reserving storage must not start the clock or change callback order. The Update phase
            // allocates a reserved world at once; other phases record the capacity and allocate it
            // when they first schedule a motion of that type, so unused phases hold no storage.
            readonly Dictionary<Type, MotionWorld> reserved = new Dictionary<Type, MotionWorld>();
            readonly Dictionary<Type, int> deferred = new Dictionary<Type, int>();
            readonly Dictionary<Type, Func<ValueTrack>> tracks = new Dictionary<Type, Func<ValueTrack>>();
            readonly List<PhaseClock> active = new List<PhaseClock>();
            readonly List<MotionWorld> typedWorlds = new List<MotionWorld>();
            MotionWorld controller, floatWorld;

            internal Phase(bool fixedStep = false, bool editor = false, bool eager = false)
            { this.fixedStep = fixedStep; this.editor = editor; this.eager = eager; }

            internal MotionWorld Get(Type type)
            {
                if (type == FloatMotionBuilder.FloatStorage && floatWorld != null && !floatWorld.IsDisposed)
                    return floatWorld;
                bool native = type == null;
                type ??= typeof(FloatMotionBuilder);
                if (!byType.TryGetValue(type, out var clock))
                {
                    clock = new PhaseClock(fixedStep, editor);
                    byType.Add(type, clock);
                    active.Add(clock);
                }
                if (clock.World != null && !clock.World.IsDisposed) return clock.World;
                if (reserved.TryGetValue(type, out var world)) reserved.Remove(type);
                else if (deferred.TryGetValue(type, out int capacity))
                {
                    deferred.Remove(type);
                    world = new MotionWorld(capacity);
                    if (tracks.TryGetValue(type, out var track)) world.PrepareTracks(track);
                }
                else world = new MotionWorld();
                clock.World = world;
                if (type == FloatMotionBuilder.FloatStorage) floatWorld = world;
                clock.StartClock();
                world.AutomaticPhase = this;
                if (native)
                {
                    controller = world;
                    world.ScheduledWorlds = typedWorlds.ToArray();
                }
                else
                {
                    typedWorlds.RemoveAll(w => w.IsDisposed);
                    typedWorlds.Add(world);
                    if (controller != null && !controller.IsDisposed) controller.ScheduledWorlds = typedWorlds.ToArray();
                }
                return world;
            }

            internal void Run()
            {
                int count = active.Count;
                for (int i = 0; i < count; i++) active[i].Run();
            }

            internal void Clear()
            {
                foreach (var clock in active) clock.Clear();
            }

            internal void Reserve(Type type, int capacity, Func<ValueTrack> track)
            {
                MotionWorld world;
                if (byType.TryGetValue(type, out var clock) && clock.World != null && !clock.World.IsDisposed) world = clock.World;
                else if (!reserved.TryGetValue(type, out world))
                {
                    if (!eager)
                    {
                        deferred[type] = Math.Max(capacity, deferred.TryGetValue(type, out int previous) ? previous : 0);
                        if (track != null) tracks[type] = track;
                        return;
                    }
                    reserved.Add(type, world = new MotionWorld());
                }
                world.EnsureCapacity(capacity);
                world.PrepareTracks(track);
            }
        }

        static readonly Type[] phases = { typeof(Loop.Initialization), typeof(Loop.EarlyUpdate), typeof(Loop.FixedUpdate), typeof(Loop.PreUpdate), typeof(Loop.Update), typeof(Loop.PreLateUpdate), typeof(Loop.PostLateUpdate), typeof(Loop.TimeUpdate) };
        static readonly Type[] markers = { typeof(MotionLoopRunners.Initialization), typeof(MotionLoopRunners.EarlyUpdate), typeof(MotionLoopRunners.FixedUpdate), typeof(MotionLoopRunners.PreUpdate), typeof(MotionLoopRunners.Update), typeof(MotionLoopRunners.PreLateUpdate), typeof(MotionLoopRunners.PostLateUpdate), typeof(MotionLoopRunners.TimeUpdate) };
        static readonly Phase[] clocks = CreateClocks();
        static Phase[] CreateClocks()
        {
            var result = new Phase[phases.Length];
            for (int i = 0; i < result.Length; i++)
                result[i] = new Phase(i == (int)LoopPhase.FixedUpdate, eager: i == (int)LoopPhase.Update);
            return result;
        }

#if UNITY_EDITOR
        static readonly Phase editClock = new Phase(editor: true);
        internal static MotionWorld EditorWorld(Type type) => editClock.Get(type);
        internal static void TickEditor() => editClock.Run();
#endif

        // Raised after every automatic phase, manual dispatcher update and MotionWorld.Tick, so
        // work batched by bindings (TMP character meshes) reaches the screen in the same frame.
        internal static event Action AfterTick;
        internal static void NotifyAfterTick() => AfterTick?.Invoke();

        static readonly ProfilerMarker updateMarker = new ProfilerMarker("MeatMotion.Update");

        static void RunUpdate()
        {
            using (updateMarker.Auto()) clocks[(int)LoopPhase.Update].Run();
            NotifyAfterTick();
        }

        static PlayerLoopSystem.UpdateFunction Runner(int index)
        {
            if (index == (int)LoopPhase.Update) return RunUpdate;
            var phase = clocks[index];
            return () =>
            {
                phase.Run();
                NotifyAfterTick();
            };
        }

        internal static MotionWorld World => GetWorld(LoopPhase.Update);
        internal static MotionWorld GetWorld(LoopPhase phase, Type type = null)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying) return editClock.Get(type);
#endif
            return clocks[(int)phase].Get(type);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            Warmup.Start();
            Clear();
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            var entries = loop.subSystemList;
            for (int i = 0; i < entries.Length; i++)
            {
                int index = Array.IndexOf(phases, entries[i].type);
                if (index < 0) continue;
                var marker = markers[index];
                var old = entries[i].subSystemList ?? Array.Empty<PlayerLoopSystem>();
                int count = 1;
                foreach (var child in old) if (child.type != marker) count++;
                var children = new PlayerLoopSystem[count];
                children[0] = new PlayerLoopSystem { type = marker, updateDelegate = Runner(index) };
                int pos = 1;
                foreach (var child in old) if (child.type != marker) children[pos++] = child;
                entries[i].subSystemList = children;
            }
            PlayerLoop.SetPlayerLoop(loop);
        }

        internal static void Clear()
        {
            foreach (var clock in clocks) clock.Clear();
#if UNITY_EDITOR
            editClock.Clear();
#endif
        }

#if UNITY_EDITOR
        // Play Mode is starting or stopping. With "Reload Domain" off nothing else separates two
        // sessions: no motion or clock may reach the next one. Settings stay.
        internal static void EndSession()
        {
            Clear();
            MotionWorld.ResetAll();
            ManualMotionDispatcher.Default.Reset();
        }
#endif

        internal static void EnsureCapacity(Type type, int capacity, Func<ValueTrack> track = null)
        {
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            foreach (var clock in clocks) clock.Reserve(type, capacity, track);
#if UNITY_EDITOR
            editClock.Reserve(type, capacity, track);
#endif
        }
    }
}
