using System;

namespace MeatMotion
{
    public struct MotionHandle : IEquatable<MotionHandle>
    {
        public int StorageId, Index, Version;
        internal MotionHandle(MotionWorld world, int slot)
        {
            StorageId = world.StorageId;
            Index = slot;
            Version = world.States[slot].Version;
        }

        internal MotionHandle(MotionNode node)
        {
            StorageId = node.World.StorageId;
            Index = node.Slot;
            Version = node.Version;
        }

        internal readonly MotionNode Node => MotionWorld.Resolve(this);
        public static readonly MotionHandle None = default;
        public override readonly string ToString() => $"MotionHandle`{StorageId} ({Index}:{Version})";
        public readonly bool Equals(MotionHandle other) => StorageId == other.StorageId && Index == other.Index && Version == other.Version;
        public override readonly bool Equals(object obj) => obj is MotionHandle other && Equals(other);
        public override readonly int GetHashCode() => HashCode.Combine(Index, Version, StorageId);
        public static bool operator ==(MotionHandle a, MotionHandle b) => a.Equals(b);
        public static bool operator !=(MotionHandle a, MotionHandle b) => !a.Equals(b);
        // Read from the slot (MotionWorld.FlagsOf): polling handles does not make their nodes.
        public readonly bool IsActive() => (MotionWorld.FlagsOf(this) & SlotFlags.Active) != 0;
        public readonly bool IsPlaying() => (MotionWorld.FlagsOf(this) & (SlotFlags.Active | SlotFlags.Ended)) == SlotFlags.Active;
        internal readonly MotionNode RequireValid() => Node ?? throw new InvalidOperationException("Motion has been destroyed or no longer exists.");
        internal readonly MotionNode RequireRoot()
        {
            var node = RequireValid();
            if (!node.Active) throw new InvalidOperationException("Motion has already been canceled or completed.");
            if (node.Owned) throw new InvalidOperationException("Cannot access the motion in sequence.");
            return node;
        }
        readonly MotionNode ReadRoot()
        {
            var node = RequireValid();
            if (node.Owned) throw new InvalidOperationException("Cannot access the motion in sequence.");
            return node;
        }
        public readonly double TotalDuration => RequireValid().Duration;
        public readonly float Duration
        {
            get { var node = RequireValid(); return node.Data.Timed ? node.Timing.Length : (float)node.Duration; }
        }
        public readonly float Delay { get { var node = RequireValid(); return node.Data.Timed ? node.Timing.Delay : 0f; } }
        public readonly int Loops { get { var node = RequireValid(); return node.Data.Timed ? node.Timing.Loops : 1; } }
        public readonly int CompletedLoops => ReadRoot().CompletedLoops;
        public float PlaybackSpeed
        {
            get => ReadRoot().Speed;
            set
            {
                if (float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
                var node = RequireRoot();
                // The root keeps its elapsed time and goes on from it at the new speed.
                double elapsed = node.World.Elapsed(node.Slot);
                node.Speed = value;
                node.Data.SpecialPlayback = node.Preserved || value != 1f;
                node.Data.Scaled = !node.Preserved && value != 1f && value >= 0f;
                node.World.SetTime(node.Slot, elapsed);
                // UI code pauses, resumes and slows tweens often: a page that keeps per-binding
                // speeds takes the new one in place instead of being built again.
                if (!FloatPages.Retime(node.World, node.RootIndex, true)) node.World.InvalidatePage(node.RootIndex);
            }
        }
        public MotionHandle Preserve()
        {
            var node = RequireRoot();
            // The speed reads 1 until the playback is special (MotionNode.Speed).
            if (!node.Data.SpecialPlayback) node.Speed = 1f;
            node.Preserved = node.Data.SpecialPlayback = true;
            node.Data.Scaled = false;
            node.World.InvalidatePage(node.RootIndex);
            return this;
        }
        public double Time
        {
            get => RequireValid().Time;
            set
            {
                if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
                var node = RequireRoot();
                // A page whose bindings each keep their own time reads the new time from the world:
                // only its samples taken ahead are dropped. Other pages are built again.
                int index = node.RootIndex;
                bool kept = FloatPages.Retime(node.World, index, false);
                if (!kept) node.World.InvalidatePage(index);
                node.Seek(value);
                if (kept) FloatPages.Published(node.World, index, node);
            }
        }
        public void Complete()
        {
            var n = RequireRoot();
            if (n.Ended) throw new InvalidOperationException("Motion has already been canceled or completed.");
            if (double.IsInfinity(n.Duration)) throw new InvalidOperationException("Cannot complete an infinite motion.");
            n.World.InvalidatePage(n.RootIndex);
            n.Seek(n.Duration, force: true);
        }
        public void Cancel()
        {
            var world = MotionWorld.ActiveWorld(this);
            if (world != null && world.CancelWithoutNode(Index)) return;
            RequireRoot().Release(false);
        }
        public bool TryComplete()
        {
            if (!IsPlaying() || Node.Owned || double.IsInfinity(Node.Duration)) return false;
            Complete();
            return true;
        }
        public bool TryCancel()
        {
            var world = MotionWorld.ActiveWorld(this);
            if (world == null) return false;
            if (world.CancelWithoutNode(Index)) return true;
            if (Node.Owned) return false;
            Cancel();
            return true;
        }
    }
}
