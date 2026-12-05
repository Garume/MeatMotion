using System;
using UnityEngine;

namespace MeatMotion.Extensions
{
    internal static class UIBinding
    {
        internal static T Require<T>(T target, string name) where T : UnityEngine.Object
            => target ? target : throw new ArgumentNullException(name);
    }
}
