using MeatMotion;
using NUnit.Framework;
using UnityEngine;

namespace MeatMotion.Tests.PlayMode
{
    public class PositionBatchTests
    {
        [Test]
        public void CompactsDeadTargetsAndPreservesOverlappingWrites()
        {
            using var batch = new LocalPositionTweens(1);
            var parent = new GameObject("parent");
            var child = new GameObject("child");
            var removed = new GameObject("removed");
            child.transform.SetParent(parent.transform, false);
            try
            {
                batch.AddWorldPosition(parent.transform, Vector3.right * 4, 2, Easing.Linear);
                batch.AddWorldPosition(removed.transform, Vector3.right * 4, 2, Easing.Linear);
                batch.AddWorldPosition(child.transform, Vector3.right * 4, 2, Easing.Linear);
                Object.DestroyImmediate(removed);
                batch.Tick(.5);
                Assert.AreEqual(2, batch.Count);
                Assert.AreEqual(Vector3.right, parent.transform.position);
                Assert.AreEqual(Vector3.right, child.transform.position);

                batch.Add(child.transform, Vector3.up * 2, .5f, Easing.Linear);
                batch.Tick(.5);
                Assert.AreEqual(2, batch.Count);
                Assert.AreEqual(Vector3.right * 2 + Vector3.up * 2, child.transform.position);
                batch.Tick(1);
                Assert.Zero(batch.Count);
                Assert.AreEqual(Vector3.right * 4, child.transform.position);
            }
            finally
            {
                if (removed) Object.DestroyImmediate(removed);
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void TargetsAddedAfterATickStartOnTheirOwnClock()
        {
            using var batch = new LocalPositionTweens(2);
            var first = new GameObject();
            var second = new GameObject();
            try
            {
                batch.Add(first.transform, Vector3.one, 1, Easing.Linear);
                batch.Tick(.5);
                batch.Add(second.transform, Vector3.one, 1, Easing.Linear);
                batch.Tick(.5);
                Assert.AreEqual(1, batch.Count);
                Assert.AreEqual(Vector3.one, first.transform.localPosition);
                Assert.AreEqual(Vector3.one * .5f, second.transform.localPosition);
                batch.Tick(.5);
                Assert.Zero(batch.Count);
                Assert.AreEqual(Vector3.one, second.transform.localPosition);
            }
            finally
            {
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
            }
        }
    }
}
