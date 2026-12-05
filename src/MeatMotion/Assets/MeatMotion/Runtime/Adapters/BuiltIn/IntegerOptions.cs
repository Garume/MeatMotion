using System;

namespace MeatMotion
{
    public enum RoundingMode : byte { ToEven, AwayFromZero, ToZero, ToPositiveInfinity, ToNegativeInfinity }

    [Serializable]
    public struct IntegerOptions : IMotionOptions, IEquatable<IntegerOptions>
    {
        public RoundingMode RoundingMode;
        public readonly bool Equals(IntegerOptions other) => RoundingMode == other.RoundingMode;
        public override readonly bool Equals(object obj) => obj is IntegerOptions other && Equals(other);
        public override readonly int GetHashCode() => (int)RoundingMode;
    }
}
