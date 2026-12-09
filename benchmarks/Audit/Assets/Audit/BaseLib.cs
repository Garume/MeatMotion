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
        }

        public override void Reset()
        {
            Array.Clear(floats, 0, floats.Length);
            Array.Clear(transforms, 0, transforms.Length);
            Array.Clear(vectors, 0, vectors.Length);
            Array.Clear(colors, 0, colors.Length);
            Array.Clear(sequences, 0, sequences.Length);
            clock = 0;
            used = 0;
        }
    }
}
