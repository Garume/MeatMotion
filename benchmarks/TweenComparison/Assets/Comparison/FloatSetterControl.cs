using System;
using UnityEngine;

namespace TweenPerformance
{
    public sealed class FloatSetterControl : MonoBehaviour
    {
        static readonly Action<float, TestClass> Setter = (value, target) => target.Value = value;
        internal TestClass[] Targets;
        internal int Frames;

        void Update()
        {
            float value = ++Frames;
            foreach (var target in Targets) Setter(value, target);
        }
    }
}
