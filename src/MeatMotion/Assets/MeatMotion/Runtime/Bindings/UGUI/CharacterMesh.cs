#if MEATMOTION_TMP
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;

namespace MeatMotion.Extensions
{
    internal sealed class CharacterBinding<T> : MotionObserver
    {
        readonly CharacterMesh mesh;
        readonly int index;
        readonly bool positionOnly;
        readonly TMPCharacterMotionUpdateAction<T> action;
        MotionHandle handle;

        internal CharacterBinding(CharacterMesh mesh, int index, TMPCharacterMotionUpdateAction<T> action, bool positionOnly)
        {
            this.mesh = mesh;
            this.positionOnly = positionOnly;
            this.index = index;
            this.action = action;
        }

        internal void Observe(MotionHandle motion)
        {
            handle = motion;
            if (motion.Node is { Active: true } node) Attach(node);
            else Release();
        }

        internal void Write(T value)
        {
            action(value, index, ref mesh.GetCharacter(index, positionOnly));
            mesh.SetDirty();
        }

        protected override void Signal(bool completed)
        {
            try { mesh.Flush(); }
            finally
            {
                // A preserved or sequence-owned motion can be sought again.
                if (handle.Node is { Active: true } node) Attach(node);
                else Release();
            }
        }
        internal void Release() => mesh.Release();
        protected override void OnReset() => Release();
    }

#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // A weak cache per text, and a queue that every update drains.
#endif
    internal sealed class CharacterMesh
    {
        struct Slot { internal long Generation; internal TMPMotionCharacter Pose; }
        static readonly ConditionalWeakTable<TMP_Text, CharacterMesh> meshes = new();
        static List<CharacterMesh> pending = new(), flushing = new();
        static CharacterMesh() => MotionUpdateDriver.AfterUpdate += FlushPending;

        readonly TMP_Text target;
        Slot[] slots = Array.Empty<Slot>();
        TMPMotionCharacter initial;
        int users;
        long generation;
        bool dirty, queued, sampled, translationsOnly;

        CharacterMesh(TMP_Text target) => this.target = target;

        internal static CharacterMesh Acquire(TMP_Text text)
        {
            var mesh = meshes.GetValue(text, static t => new CharacterMesh(t));
            if (mesh.users++ == 0) text.OnPreRenderText += mesh.OnRebuild;
            // A new binding starts from the current text color and an identity transform.
            mesh.generation++;
            mesh.translationsOnly = true;
            mesh.initial = new TMPMotionCharacter { Color = text.color, Rotation = Quaternion.identity, Scale = Vector3.one };
            mesh.sampled = mesh.dirty = false;
            return mesh;
        }

        internal void Release()
        {
            if (--users == 0)
            {
                target.OnPreRenderText -= OnRebuild;
                dirty = false;
            }
        }

        internal ref TMPMotionCharacter GetCharacter(int index, bool positionOnly)
        {
            if (!positionOnly) translationsOnly = false;
            if (index >= slots.Length) Array.Resize(ref slots, Math.Max(Math.Max(8, slots.Length * 2), checked(index + 1)));
            ref var slot = ref slots[index];
            if (slot.Generation != generation) { slot.Generation = generation; slot.Pose = initial; }
            return ref slot.Pose;
        }

        internal void SetDirty()
        {
            sampled = dirty = true;
            if (queued) return;
            queued = true;
            pending.Add(this);
        }

        static void FlushPending()
        {
            if (pending.Count == 0) return;
            (pending, flushing) = (flushing, pending);
            foreach (var mesh in flushing)
            {
                mesh.queued = false;
                try { mesh.Flush(); }
                catch (Exception error) { MotionDispatcher.Report(error); }
            }
            flushing.Clear();
        }

        internal void Flush()
        {
            if (!dirty || !target || !target.isActiveAndEnabled) return;
            if (target.havePropertiesChanged || target.textInfo.characterCount == 0 ||
                target.geometrySortingOrder != VertexSortingOrder.Normal)
            {
                // OnPreRenderText applies the pose to the regenerated mesh before upload.
                target.ForceMeshUpdate();
                return;
            }
            Apply(target.textInfo);
            target.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Colors32);
        }

        void OnRebuild(TMP_TextInfo info)
        {
            if (users != 0 && sampled) Apply(info);
        }

        void Apply(TMP_TextInfo info)
        {
            dirty = false;
            Color32 labelColor = initial.Color;
            for (int i = 0; i < info.characterCount; i++)
            {
                ref var glyph = ref info.characterInfo[i];
                if (!glyph.isVisible) continue;
                ref var mesh = ref info.meshInfo[glyph.materialReferenceIndex];
                int offset = glyph.vertexIndex;
                ref var pose = ref initial;
                if (i < slots.Length && slots[i].Generation == generation) pose = ref slots[i].Pose;
                Color32 color = translationsOnly ? labelColor : (Color32)pose.Color;
                var colors = mesh.colors32;
                colors[offset] = colors[offset + 1] = colors[offset + 2] = colors[offset + 3] = color;

                // TMP keeps these four layout vertices independent of the uploaded mesh.
                // Reading them each time also handles line wraps, fallback fonts and text edits.
                var bl = glyph.vertex_BL.position;
                var tl = glyph.vertex_TL.position;
                var tr = glyph.vertex_TR.position;
                var br = glyph.vertex_BR.position;
                var vertices = mesh.vertices;
                if (translationsOnly || (pose.Rotation.Equals(Quaternion.identity) && pose.Scale.Equals(Vector3.one)))
                {
                    vertices[offset] = bl + pose.Position;
                    vertices[offset + 1] = tl + pose.Position;
                    vertices[offset + 2] = tr + pose.Position;
                    vertices[offset + 3] = br + pose.Position;
                }
                else
                {
                    var center = (bl + tr) * .5f;
                    var matrix = Matrix4x4.TRS(center + pose.Position, pose.Rotation, pose.Scale);
                    vertices[offset] = matrix.MultiplyPoint3x4(bl - center);
                    vertices[offset + 1] = matrix.MultiplyPoint3x4(tl - center);
                    vertices[offset + 2] = matrix.MultiplyPoint3x4(tr - center);
                    vertices[offset + 3] = matrix.MultiplyPoint3x4(br - center);
                }
            }
        }
    }
}
#endif
