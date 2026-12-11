using System;
using UnityEngine;

namespace Audit
{
    // The floor every library pays: each live tween's setter called once a frame, in creation order,
    // through the same delegate the libraries are given (Action<float, Target>, or a Transform position
    // write). No easing, no time per tween: the value is the frame's clock. A delayed tween is written
    // too, so this is a little more setter work than a library does during a delay. A sequence writes
    // one child a frame (the one that plays). Seek and Speed change nothing here.
    public sealed class BaseLib : Lib
    {
        static readonly Action<float, Target> Set = (v, t) => t.Value = v;
        Target[] floats = new Target[0];
        Transform[] transforms = new Transform[0];
        static readonly Action<Vector3, VTarget> SetV = (v, t) => t.V = v;
        static readonly Action<Color, VTarget> SetC = (v, t) => t.C = v;
        VTarget[] vectors = new VTarget[0];
        VTarget[] colors = new VTarget[0];
        Target[][] sequences = new Target[0][];
        int[] sequenceOffsets = new int[0];
        int[] sequenceChildren = new int[0];
        double clock;
        // One past the highest slot used since the last Reset: the loops stop there.
        int used;

        // "basew": the float targets are written directly (Target.Value = v), without the delegate: the
        // floor for a library whose bindings are generated writers (plan 3, Binding).
        readonly bool direct;
        public BaseLib(bool direct = false) { this.direct = direct; }
        public override string Name => direct ? "basew" : "base";

        public override void Init(int capacity)
        {
            if (floats.Length < capacity)
            {
                Array.Resize(ref floats, capacity);
                Array.Resize(ref transforms, capacity);
                Array.Resize(ref vectors, capacity);
                Array.Resize(ref colors, capacity);
                Array.Resize(ref sequences, capacity);
                Array.Resize(ref sequenceOffsets, capacity);
                Array.Resize(ref sequenceChildren, capacity);
            }
        }

        public override void Update(double dt)
        {
            clock += dt;
            float v = (float)(clock % 1.0);
            var set = Set;
            var f = floats;
            int n = used;
            if (direct)
                for (int i = 0; i < n; i++)
                {
                    var target = f[i];
                    if (target != null) target.Value = v;
                }
            else
                for (int i = 0; i < n; i++)
                {
                    var target = f[i];
                    if (target != null) set(v, target);
                }
            var tr = transforms;
            for (int i = 0; i < n; i++)
            {
                var target = tr[i];
                if (!ReferenceEquals(target, null)) target.position = new Vector3(v, v, v);
            }
            var vs = vectors; var setV = SetV;
            for (int i = 0; i < n; i++)
            {
                var target = vs[i];
                if (target != null) setV(new Vector3(v, v, v), target);
            }
            var cs = colors; var setC = SetC;
            for (int i = 0; i < n; i++)
            {
                var target = cs[i];
                if (target != null) setC(new Color(v, v, v, v), target);
            }
            WriteMixAndUi(v);
            var s = sequences;
            for (int i = 0; i < n; i++)
            {
                var targets = s[i];
                if (targets == null) continue;
                int child = (int)(clock / 0.25) % sequenceChildren[i];
                set(v, targets[sequenceOffsets[i] + child]);
            }
        }

        public override void Float(int slot, Target target, float duration, int ease, float delay, bool yoyo) { floats[slot] = target; if (slot >= used) used = slot + 1; }
        public override void Vector(int slot, Transform target, float duration) { transforms[slot] = target; if (slot >= used) used = slot + 1; }

        public override void Sequence(int slot, Target[] targets, int offset, int children, float childDuration)
        {
            sequences[slot] = targets;
            sequenceOffsets[slot] = offset;
            sequenceChildren[slot] = children;
            if (slot >= used) used = slot + 1;
        }

        public override void Vec3(int slot, VTarget target, float duration, int ease, float delay, bool yoyo) { vectors[slot] = target; if (slot >= used) used = slot + 1; }
        public override void Col(int slot, VTarget target, float duration, int ease, float delay, bool yoyo) { colors[slot] = target; if (slot >= used) used = slot + 1; }
        public override void Pos(int slot, Transform target, float duration, int ease, float delay, bool yoyo) { transforms[slot] = target; if (slot >= used) used = slot + 1; }
        public override void Seek(int slot, double time) { }
        public override void Speed(int slot, float speed) { }

        public override void Cancel(int slot)
        {
            floats[slot] = null;
            transforms[slot] = null;
            vectors[slot] = null;
            colors[slot] = null;
            sequences[slot] = null;
            // A cancelled mix or ui slot stays in its list until the next update finds it empty.
            if (slot < mix.Length) { mix[slot] = null; ui[slot] = null; uiDone[slot] = null; }
        }

        public override void Reset()
        {
            Array.Clear(floats, 0, floats.Length);
            Array.Clear(transforms, 0, transforms.Length);
            Array.Clear(vectors, 0, vectors.Length);
            Array.Clear(colors, 0, colors.Length);
            Array.Clear(sequences, 0, sequences.Length);
            Array.Clear(mix, 0, mix.Length);
            Array.Clear(mixListed, 0, mixListed.Length);
            Array.Clear(mixCounts, 0, MixTypes);
            Array.Clear(ui, 0, ui.Length);
            Array.Clear(uiPos, 0, uiPos.Length);
            uiCount = 0;
            Array.Clear(uiDone, 0, uiDone.Length);
            clock = 0;
            used = 0;
        }
        // ---------- mix and ui sets ----------
        // mix: the setter of each tween's type with the clock's value, from the end of its delay to its end (the final
        // value once, then it leaves its type's list), and the start value when it is created (ImmediateBind).
        // ui (the floor of gate U1): a property is written only in the frames its tween would write it (not during
        // a delay, not after the end; endless pulses always), and at the end the final value is written and the
        // callback runs, so the fades and moves restart as they do in the libraries. No easing, no loops.
        MixTarget[] mix = new MixTarget[0];
        const int MixTypes = 6;
        readonly int[][] mixLists = { new int[0], new int[0], new int[0], new int[0], new int[0], new int[0] };
        readonly int[] mixCounts = new int[MixTypes];
        int[] mixPos = new int[0];
        double[] mixStart = new double[0], mixEnd = new double[0];
        byte[] mixListed = new byte[0]; // the slot's type + 1 while it is in a list
        Component[] ui = new Component[0];
        byte[] uiKind = new byte[0]; // 0 CanvasGroup.alpha, 1 anchoredPosition, 2 localScale, 3 Image.color
        // The ui slots with a tween, so that an idle frame looks at none (uiPos: place in uiList + 1, 0 when not listed).
        int[] uiList = new int[0], uiPos = new int[0];
        int uiCount;
        double[] uiStart = new double[0], uiEnd = new double[0]; // clock at which writing starts and ends (end +inf: endless)
        Action[] uiDone = new Action[0];
        static readonly Action<float, MixTarget> MixF = (v, t) => t.F = v;
        static readonly Action<Vector2, MixTarget> MixV2 = (v, t) => t.V2 = v;
        static readonly Action<Vector3, MixTarget> MixV3 = (v, t) => t.V3 = v;
        static readonly Action<Vector4, MixTarget> MixV4 = (v, t) => t.V4 = v;
        static readonly Action<Color, MixTarget> MixC = (v, t) => t.C = v;
        static readonly Action<Quaternion, MixTarget> MixQ = (v, t) => t.Q = v;

        void Grow(int slot)
        {
            if (slot < mix.Length) return;
            int n = Math.Max(slot + 1, mix.Length * 2);
            Array.Resize(ref mix, n); Array.Resize(ref mixPos, n); Array.Resize(ref mixListed, n); Array.Resize(ref ui, n); Array.Resize(ref uiKind, n);
            Array.Resize(ref uiStart, n); Array.Resize(ref uiEnd, n); Array.Resize(ref uiDone, n);
            Array.Resize(ref mixStart, n); Array.Resize(ref mixEnd, n); Array.Resize(ref uiPos, n); Array.Resize(ref uiList, n);
        }

        public override void Mix(int slot, MixTarget target, in MixSpec spec)
        {
            Grow(slot);
            mix[slot] = target;
            mixStart[slot] = clock + spec.Delay;
            mixEnd[slot] = clock + spec.Length;
            WriteMix(spec.Type, target, 0f); // ImmediateBind
            // The slot's place in its type's list (a recreated slot may change type).
            int type = spec.Type, was = mixListed[slot] - 1;
            if (was == type) return;
            if (was >= 0)
            {
                var old = mixLists[was];
                int at = mixPos[slot], last = old[--mixCounts[was]];
                old[at] = last;
                mixPos[last] = at;
            }
            if (mixCounts[type] == mixLists[type].Length) Array.Resize(ref mixLists[type], Math.Max(16, mixLists[type].Length * 2));
            mixPos[slot] = mixCounts[type];
            mixLists[type][mixCounts[type]++] = slot;
            mixListed[slot] = (byte)(type + 1);
        }
        void Ui(int slot, Component target, int kind, float delay, float duration, Action done)
        {
            Grow(slot);
            ui[slot] = target; uiKind[slot] = (byte)kind; uiDone[slot] = done;
            uiStart[slot] = clock + delay;
            uiEnd[slot] = duration < 0 ? double.PositiveInfinity : clock + delay + duration;
            if (uiPos[slot] == 0) { uiList[uiCount] = slot; uiPos[slot] = ++uiCount; }
            WriteUi(slot, 0f); // both libraries write the start value when a tween is created (ImmediateBind)
        }

        static void WriteMix(int type, MixTarget t, float v)
        {
            switch (type)
            {
                case 0: MixF(v, t); break;
                case 1: MixV2(new Vector2(v, v), t); break;
                case 2: MixV3(new Vector3(v, v, v), t); break;
                case 3: MixV4(new Vector4(v, v, v, v), t); break;
                case 4: MixC(new Color(v, v, v, v), t); break;
                default: MixQ(new Quaternion(0, 0, v, 1), t); break;
            }
        }

        void WriteUi(int i, float x)
        {
            var t = ui[i];
            switch (uiKind[i])
            {
                case 0: ((CanvasGroup)t).alpha = x; break;
                case 1: ((RectTransform)t).anchoredPosition = new Vector2(x, x); break;
                case 2: ((Transform)t).localScale = new Vector3(x, x, 1); break;
                default: ((UnityEngine.UI.Image)t).color = new Color(x, x, x, 1); break;
            }
        }
        public override void UiFade(int slot, CanvasGroup group, float from, float to, float duration, int ease, Action onComplete) => Ui(slot, group, 0, 0, duration, onComplete);
        public override void UiMove(int slot, RectTransform rect, Vector2 from, Vector2 to, float duration, int ease, float delay, Action onDone) => Ui(slot, rect, 1, delay, duration, onDone);
        public override void UiPulse(int slot, Component target, int kind, float duration, int ease, float delay) => Ui(slot, target, kind == 0 ? 3 : 2, delay, -1, null);
        public override void UiScreen(int slot, Component target, int kind, bool show, float duration, int ease) => Ui(slot, target, kind, 0, duration, null);

        void WriteMixAndUi(float v)
        {
            // By type, as both libraries keep each type apart: one switch per tween in slot order made this
            // floor slower than LitMotion on the six-type rows (records 2026-12-08, log 79 (h)).
            var m = mix;
            var start = mixStart;
            var end = mixEnd;
            double now = clock;
            for (int type = 0; type < MixTypes; type++)
            {
                var list = mixLists[type];
                // Backwards, so that a removal moves in a slot already handled.
                for (int j = mixCounts[type] - 1; j >= 0; j--)
                {
                    int i = list[j];
                    var t = m[i];
                    if (t == null || now >= end[i])
                    {
                        if (t != null) WriteMix(type, t, 1f);
                        int last = list[--mixCounts[type]];
                        list[j] = last;
                        mixPos[last] = j;
                        mixListed[i] = 0;
                        continue;
                    }
                    if (now < start[i]) continue;
                    switch (type)
                    {
                        case 0: MixF(v, t); break;
                        case 1: MixV2(new Vector2(v, v), t); break;
                        case 2: MixV3(new Vector3(v, v, v), t); break;
                        case 3: MixV4(new Vector4(v, v, v, v), t); break;
                        case 4: MixC(new Color(v, v, v, v), t); break;
                        default: MixQ(new Quaternion(0, 0, v, 1), t); break;
                    }
                }
            }
            // Backwards over the listed slots. A callback may start a tween in any slot (the arrays may grow, the
            // list gains it at its end): they are read again each time, and a tween added here waits a frame.
            for (int j = uiCount - 1; j >= 0; j--)
            {
                if (j >= uiCount) continue;
                int i = uiList[j];
                var t = ui[i];
                if (!ReferenceEquals(t, null) && clock < uiStart[i]) continue;
                bool ended = ReferenceEquals(t, null) || clock >= uiEnd[i];
                if (!ReferenceEquals(t, null)) WriteUi(i, ended ? 1f : v);
                if (!ended) continue;
                int last = uiList[--uiCount];
                uiList[j] = last;
                uiPos[last] = j + 1;
                uiPos[i] = 0;
                var done = uiDone[i];
                ui[i] = null; uiDone[i] = null;
                done?.Invoke();
            }
        }
    }
}
