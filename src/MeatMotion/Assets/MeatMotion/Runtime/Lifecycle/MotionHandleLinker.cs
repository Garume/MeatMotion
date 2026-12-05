using System.Collections.Generic;
using UnityEngine;

namespace MeatMotion
{
    [AddComponentMenu(""), DisallowMultipleComponent]
    internal sealed class MotionHandleLinker : MonoBehaviour
    {
        List<MotionHandle> destroy, disable, complete;
        int untilSweep = 32;

        internal void Register(MotionHandle handle, LinkBehavior behavior)
        {
            switch (behavior)
            {
                case LinkBehavior.CancelOnDestroy: (destroy ??= new()).Add(handle); break;
                case LinkBehavior.CancelOnDisable: (disable ??= new()).Add(handle); break;
                case LinkBehavior.CompleteOnDisable: (complete ??= new()).Add(handle); break;
            }
            if (--untilSweep > 0) return;
            destroy?.RemoveAll(static h => !h.IsActive());
            disable?.RemoveAll(static h => !h.IsActive());
            complete?.RemoveAll(static h => !h.IsActive());
            untilSweep = 32 + (destroy?.Count ?? 0) + (disable?.Count ?? 0) + (complete?.Count ?? 0);
        }

        void OnDisable()
        {
            var cancelBatch = disable;
            var completeBatch = complete;
            disable = complete = null;
            if (cancelBatch != null) foreach (var h in cancelBatch) h.TryCancel();
            if (completeBatch == null) return;
            foreach (var h in completeBatch)
            {
                h.TryComplete();
                if (h.IsActive()) Register(h, LinkBehavior.CompleteOnDisable);
            }
        }

        void OnDestroy()
        {
            var batch = destroy;
            destroy = null;
            if (batch != null) foreach (var h in batch) h.TryCancel();
        }
    }
}
