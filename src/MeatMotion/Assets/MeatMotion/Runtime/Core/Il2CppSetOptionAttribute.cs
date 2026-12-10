using System;

namespace Unity.IL2CPP.CompilerServices
{
    // IL2CPP reads an attribute of this name to leave checks out of the C++ it generates (Unity manual,
    // "Runtime checks performance in IL2CPP"); Unity does not ship the type, so each assembly defines it.
    // The page loops index arrays with roots, slots and page offsets that the tests check under Mono and
    // CoreCLR, where the checks stay. Calls into user code (the sinks' delegates) keep their checks.
    internal enum Option
    {
        NullChecks = 1,
        ArrayBoundsChecks = 2,
        DivideByZeroChecks = 3,
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method | AttributeTargets.Property,
        Inherited = false, AllowMultiple = true)]
    internal sealed class Il2CppSetOptionAttribute : Attribute
    {
        public Option Option { get; }
        public object Value { get; }

        public Il2CppSetOptionAttribute(Option option, object value)
        {
            Option = option;
            Value = value;
        }
    }
}
