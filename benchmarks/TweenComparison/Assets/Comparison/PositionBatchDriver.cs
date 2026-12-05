using UnityEngine;
using MeatMotion;

namespace TweenPerformance
{
    public sealed class PositionBatchDriver : MonoBehaviour
    {
        public LocalPositionTweens Tweens;
        void Update() => Tweens?.Tick(Time.deltaTime);
        void OnDestroy() => Tweens?.Dispose();
    }
}
