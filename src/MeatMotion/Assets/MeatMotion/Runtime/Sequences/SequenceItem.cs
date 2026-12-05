namespace MeatMotion
{
    internal readonly struct SequenceItem
    {
        internal readonly double Start;
        internal readonly MotionHandle Handle;
        readonly MotionNode node;
        internal readonly int Order;
        internal SequenceItem(double start, MotionHandle handle, MotionNode node, int order)
        { Start = start; Handle = handle; this.node = node; Order = order; }
        internal void Seek(double time)
        {
            if (node.Active && node.Version == Handle.Version) node.SeekChild(time - Start);
        }
    }
}
